using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Http;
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

    // IdempotencyFilter puts the key and the hash on the request before the endpoint runs.
    private static DefaultHttpContext NewRequest()
    {
        var http = new DefaultHttpContext();
        http.Features.Set(new IdempotencyRequest(Guid.NewGuid().ToString(), new string('0', 64)));

        return http;
    }
}
