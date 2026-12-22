using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// HandlerRunner only adapts HTTP: it reads the key that IdempotencyFilter put on the request, hands it to the
// ledger's IdempotentExecutor and turns the result into a response. Retry and replay are covered by
// IdempotentExecutorTests.
[Collection(SqlServerCollection.Name)]
public sealed class HandlerRunnerTests(SqlServerFixture fixture)
{
    private readonly HandlerRunner _runner = fixture.ApiServices.GetRequiredService<HandlerRunner>();

    [Fact]
    public async Task Run_UsesRequestKey_AndSerializesWithApiOptions()
    {
        var ct = TestContext.Current.CancellationToken;
        var http = NewRequest();

        var first = await _runner.RunAsync<LedgerDbContext, object>(
            http, StatusCodes.Status201Created, (_, _) => Task.FromResult<object>(new { Amount = 10m }), ct);
        var replay = await _runner.RunAsync<LedgerDbContext, object>(
            http, StatusCodes.Status201Created, (_, _) => Task.FromResult<object>(new { Amount = 99m }), ct);

        // camelCase and 2 decimal places come from the API's JSON options.
        Assert.Equal(new IdempotentResponse(StatusCodes.Status201Created, """{"amount":10.00}""", Replayed: false), first);
        Assert.Equal(first with { Replayed = true }, replay);
    }

    [Fact]
    public async Task Run_WithoutResult_Returns204WithEmptyBody()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _runner.RunAsync<LedgerDbContext>(NewRequest(), (_, _) => Task.CompletedTask, ct);

        Assert.Equal(new IdempotentResponse(StatusCodes.Status204NoContent, string.Empty, Replayed: false), response);
    }

    // IdempotencyFilter puts the key and the hash on the request before the endpoint runs.
    private static DefaultHttpContext NewRequest()
    {
        var http = new DefaultHttpContext();
        http.Features.Set(new IdempotencyRequest(Guid.NewGuid().ToString(), new string('0', 64)));

        return http;
    }
}
