using System.Net;
using System.Net.Http.Json;

using CoreBanking.Hosting.Auth;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

[Collection(ReconciliationCollection.Name)]
public sealed class AuthorizationTests(ReconciliationFixture fixture) : IAsyncDisposable
{
    private readonly ReconciliationServiceFactory _api = new(fixture.Configuration.GetConnectionString("Reconciliation")!);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    [Fact]
    public async Task GetReconciliation_WithoutToken_Returns401WithCode()
    {
        var response = await _api.CreateClient().WithoutToken().GetAsync("/reconciliations?date=2026-04-20", Ct);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    // A token for the ledger's API must not open this service.
    [Fact]
    public async Task GetReconciliation_WithTokenForOtherAudience_Returns401()
    {
        var client = _api.CreateClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, TestTokens.AllRoles));

        var response = await client.GetAsync("/reconciliations?date=2026-04-20", Ct);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task GetReconciliation_AsAnalyst_Returns200()
    {
        using var statement = new MultipartFormDataContent
        {
            { new StringContent("2026-04-20"), "date" },
            { new ByteArrayContent("external_reference,date,amount\n"u8.ToArray()), "file", "extrato.csv" },
        };
        (await ClientAs("operator").PostAsync("/statements", statement, Ct)).EnsureSuccessStatusCode();

        var response = await ClientAs("analyst").GetAsync("/reconciliations?date=2026-04-20", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task UploadStatement_WithoutOperator_Returns403()
    {
        using var statement = new MultipartFormDataContent { { new StringContent("2026-04-20"), "date" } };

        var response = await ClientAs("analyst", "supervisor", "reporting").PostAsync("/statements", statement, Ct);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden");
    }

    // A route that declares nothing falls back to Read, which every role has: not enough for a write.
    [Fact]
    public void EveryWriteRoute_DeclaresItsPolicy()
    {
        var writes = _api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Any(m => m != HttpMethods.Get) == true)
            .ToList();

        Assert.NotEmpty(writes);
        Assert.All(writes, e => Assert.Contains(
            e.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy is not (null or CoreBankingPolicies.Read)));
    }

    // An accepted statement replaces the one of its date, so the log has to say who sent it.
    [Fact]
    public async Task UploadStatement_LogsWhoSentIt()
    {
        using var statement = new MultipartFormDataContent
        {
            { new StringContent("2026-04-22"), "date" },
            { new ByteArrayContent("external_reference,date,amount\n"u8.ToArray()), "file", "extrato.csv" },
        };
        var client = _api.CreateClient().WithToken(TestTokens.Create(
            TestTokens.ReconciliationAudience, ["operator"], subject: "user-42", clientId: "client-42"));

        (await client.PostAsync("/statements", statement, Ct)).EnsureSuccessStatusCode();

        var requestLog = Assert.Single(
            _api.Services.GetFakeLogCollector().GetSnapshot(), r => r.GetStructuredStateValue("UserId") == "user-42");
        Assert.Equal("client-42", requestLog.GetStructuredStateValue("ClientId"));
        Assert.Equal("/statements", requestLog.GetStructuredStateValue("Path"));
        Assert.Equal("200", requestLog.GetStructuredStateValue("StatusCode"));
    }

    private HttpClient ClientAs(params string[] roles) =>
        _api.CreateClient().WithToken(TestTokens.Create(TestTokens.ReconciliationAudience, roles));

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.Equal(code, problem!.Extensions["code"]?.ToString());
    }
}
