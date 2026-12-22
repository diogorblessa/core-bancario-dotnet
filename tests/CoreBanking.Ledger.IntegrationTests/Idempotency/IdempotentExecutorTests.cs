using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Deposits;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure.Idempotency;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Idempotency;

// Each attempt opens a transaction, so these tests need the database. The DbContext stands in for the handler:
// a different instance on each attempt proves that each attempt has its own scope.
[Collection(SqlServerCollection.Name)]
public sealed class IdempotentExecutorTests(SqlServerFixture fixture)
{
    private const int Created = 201;

    private static readonly string AnyHash = new('0', 64);

    private readonly IdempotentExecutor _executor = fixture.ApiServices.GetRequiredService<IdempotentExecutor>();

    [Fact]
    public async Task Conflict_RetriesWithHandlerFromNewScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var seen = new List<LedgerDbContext>();

        var result = await _executor.ExecuteAsync<LedgerDbContext, string>(
            NewKey(),
            AnyHash,
            Created,
            (db, _) =>
            {
                seen.Add(db);

                return seen.Count < 3 ? throw new ConcurrencyConflictException() : Task.FromResult("ok");
            },
            Quote,
            ct);

        Assert.Equal(new IdempotentResult(Created, "\"ok\"", Replayed: false), result);
        Assert.Equal(3, seen.Distinct().Count());
    }

    [Fact]
    public async Task ConflictOnEveryAttempt_ThrowsAfterThreeAttempts()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = 0;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => _executor.ExecuteAsync<LedgerDbContext, string>(
            NewKey(),
            AnyHash,
            Created,
            (_, _) =>
            {
                attempts++;

                throw new ConcurrencyConflictException();
            },
            Quote,
            ct));

        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task SameKeySameHash_ReplaysSavedBodyWithoutRunningAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = NewKey();
        var runs = 0;

        Task<string> Handle(LedgerDbContext db, CancellationToken token)
        {
            runs++;

            return Task.FromResult($"run {runs}");
        }

        var first = await _executor.ExecuteAsync<LedgerDbContext, string>(key, AnyHash, Created, Handle, Quote, ct);
        var second = await _executor.ExecuteAsync<LedgerDbContext, string>(key, AnyHash, Created, Handle, Quote, ct);

        Assert.Equal(new IdempotentResult(Created, "\"run 1\"", Replayed: false), first);
        Assert.Equal(new IdempotentResult(Created, "\"run 1\"", Replayed: true), second);
        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task SameKeyDifferentHash_ThrowsKeyReuseMismatch()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = NewKey();

        await _executor.ExecuteAsync<LedgerDbContext, string>(
            key, AnyHash, Created, (_, _) => Task.FromResult("first"), Quote, ct);

        var error = await Assert.ThrowsAsync<DomainException>(() => _executor.ExecuteAsync<LedgerDbContext, string>(
            key, new string('1', 64), Created, (_, _) => Task.FromResult("second"), Quote, ct));

        Assert.Equal("idempotency.key_reuse_mismatch", error.Code);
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

        var key = NewKey();
        var winner = IdempotencyRecord.Create(key, AnyHash, Created, """{"winner":true}""", DateTimeOffset.UtcNow);
        var rolledBackEntryId = Guid.Empty;

        var result = await _executor.ExecuteAsync<DepositHandler, PostingResult>(
            key,
            AnyHash,
            Created,
            async (handler, token) =>
            {
                var posted = await handler.HandleAsync(new DepositCommand(accountId, 100m, null, "EXT-RACE", null), token);
                rolledBackEntryId = posted.JournalEntryId;

                await using var other = fixture.CreateScope();
                other.Idempotency.Add(winner);
                await other.UnitOfWork.SaveChangesAsync(token);

                return posted;
            },
            posted => posted.JournalEntryId.ToString(),
            ct);

        Assert.Equal(new IdempotentResult(Created, """{"winner":true}""", Replayed: true), result);

        await using var reader = fixture.CreateScope();
        Assert.True((await reader.Accounts.GetByIdAsync(accountId, ct))!.CurrentBalance.IsZero);

        // The entry was saved before the failure: it and its outbox event must be rolled back together.
        Assert.NotEqual(Guid.Empty, rolledBackEntryId);
        Assert.Null(await reader.Entries.GetByIdAsync(rolledBackEntryId, ct));
        Assert.False(await reader.Db.OutboxMessages.AnyAsync(m => m.Payload.Contains(rolledBackEntryId.ToString()), ct));
    }

    private static string NewKey() => Guid.NewGuid().ToString();

    private static string Quote(string value) => $"\"{value}\"";
}
