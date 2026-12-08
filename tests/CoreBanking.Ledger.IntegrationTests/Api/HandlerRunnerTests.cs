using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Deposits;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Each attempt opens a transaction, so these tests need the database. The DbContext stands in for the handler:
// a different instance on each attempt proves that each attempt has its own scope.
[Collection(SqlServerCollection.Name)]
public sealed class HandlerRunnerTests(SqlServerFixture fixture)
{
    private readonly HandlerRunner _runner = fixture.ApiServices.GetRequiredService<HandlerRunner>();

    [Fact]
    public async Task Conflict_RetriesWithHandlerFromNewScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var seen = new List<LedgerDbContext>();

        var response = await _runner.RunAsync<LedgerDbContext, string>(
            NewRequest(),
            StatusCodes.Status201Created,
            (db, _) =>
            {
                seen.Add(db);

                return seen.Count < 3 ? throw new ConcurrencyConflictException() : Task.FromResult("ok");
            },
            ct);

        Assert.Equal(new IdempotentResponse(StatusCodes.Status201Created, "\"ok\"", Replayed: false), response);
        Assert.Equal(3, seen.Distinct().Count());
    }

    [Fact]
    public async Task ConflictOnEveryAttempt_ThrowsAfterThreeAttempts()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => _runner.RunAsync<LedgerDbContext>(
            NewRequest(),
            (_, _) =>
            {
                attempts++;

                throw new ConcurrencyConflictException();
            },
            ct));

        Assert.Equal(3, attempts);
    }

    // Another request saves the same key while this one is still running: the primary key rejects this one,
    // its deposit is rolled back with it, and the next attempt replays the other request's response.
    [Fact]
    public async Task KeySavedByAnotherRequest_RollsBackAndReplaysIt()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;

        await using (var setup = fixture.CreateScope())
        {
            accountId = (await setup.CreateCustomerAsync(ct)).AccountId;
        }

        var http = NewRequest();
        var request = http.Features.GetRequiredFeature<IdempotencyRequest>();
        var winner = IdempotencyRecord.Create(
            request.Key, request.RequestHash, StatusCodes.Status201Created, """{"winner":true}""", DateTimeOffset.UtcNow);
        var rolledBackEntryId = Guid.Empty;

        var response = await _runner.RunAsync<DepositHandler, PostingResult>(
            http,
            StatusCodes.Status201Created,
            async (handler, token) =>
            {
                var posted = await handler.HandleAsync(new DepositCommand(accountId, 100m, null, "EXT-RACE", null), token);
                rolledBackEntryId = posted.JournalEntryId;

                await using var other = fixture.CreateScope();
                other.Idempotency.Add(winner);
                await other.UnitOfWork.SaveChangesAsync(token);

                return posted;
            },
            ct);

        Assert.Equal(new IdempotentResponse(StatusCodes.Status201Created, """{"winner":true}""", Replayed: true), response);

        await using var reader = fixture.CreateScope();
        Assert.True((await reader.Accounts.GetByIdAsync(accountId, ct))!.CurrentBalance.IsZero);

        // The entry was saved before the failure: it and its outbox event must be rolled back together.
        Assert.NotEqual(Guid.Empty, rolledBackEntryId);
        Assert.Null(await reader.Entries.GetByIdAsync(rolledBackEntryId, ct));
        Assert.False(await reader.Db.OutboxMessages.AnyAsync(m => m.Payload.Contains(rolledBackEntryId.ToString()), ct));
    }

    // IdempotencyFilter puts the key and the hash on the request before the endpoint runs.
    private static DefaultHttpContext NewRequest()
    {
        var http = new DefaultHttpContext();
        http.Features.Set(new IdempotencyRequest(Guid.NewGuid().ToString(), new string('0', 64)));

        return http;
    }
}
