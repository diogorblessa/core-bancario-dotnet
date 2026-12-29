using System.Net;
using System.Net.Http.Json;

using CoreBanking.Hosting.Auth;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Who may call what. The other tests of this project use a token with the four roles.
[Collection(SqlServerCollection.Name)]
public sealed class AuthorizationTests(SqlServerFixture fixture)
{
    private const string AnyPeriod = "/periods/2999-12";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_WithoutToken_Returns401WithCode()
    {
        var response = await fixture.CreateAnonymousApiClient().GetAsync(AnyPeriod, Ct);

        await response.AssertProblemAsync(401, "auth.unauthenticated", Ct);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    // A token for the reconciliation service must not open the ledger.
    [Fact]
    public async Task Get_WithTokenForOtherAudience_Returns401()
    {
        var client = fixture.CreateApiClient()
            .WithToken(TestTokens.Create(TestTokens.ReconciliationAudience, TestTokens.AllRoles));

        var response = await client.GetAsync(AnyPeriod, Ct);

        await response.AssertProblemAsync(401, "auth.unauthenticated", Ct);
    }

    [Fact]
    public async Task Get_WithExpiredToken_Returns401()
    {
        var client = fixture.CreateApiClient()
            .WithToken(TestTokens.Create(TestTokens.LedgerAudience, TestTokens.AllRoles, lifetime: TimeSpan.FromMinutes(-10)));

        var response = await client.GetAsync(AnyPeriod, Ct);

        await response.AssertProblemAsync(401, "auth.unauthenticated", Ct);
    }

    [Theory]
    [InlineData("analyst")]
    [InlineData("supervisor")]
    [InlineData("operator")]
    [InlineData("reporting")]
    public async Task Get_AsAnyRole_Returns200(string role)
    {
        var response = await fixture.CreateApiClientAs(role).GetAsync(AnyPeriod, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Logging in is not enough: a user of the realm without a role reads nothing.
    [Fact]
    public async Task Get_WithoutAnyRole_Returns403WithCode()
    {
        var response = await fixture.CreateApiClientAs().GetAsync(AnyPeriod, Ct);

        await response.AssertProblemAsync(403, "auth.forbidden", Ct);
    }

    // The operator books entries but does not close the books: the same machine credential must not do both by accident.
    [Theory]
    [InlineData("analyst")]
    [InlineData("operator")]
    [InlineData("reporting")]
    public async Task ClosePeriod_WithoutSupervisor_Returns403WithCode(string role)
    {
        var response = await fixture.CreateApiClientAs(role).PostAsync("/periods/2026-01/close", null, Ct);

        await response.AssertProblemAsync(403, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task ClosePeriod_AsSupervisor_Returns200()
    {
        string period;

        await using (var scope = fixture.CreateScope())
        {
            period = (await scope.NextPeriodToCloseAsync(Ct)).ToString();
        }

        var response = await fixture.CreateApiClientAs("supervisor").PostAsync($"/periods/{period}/close", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Authorization runs before the body is read, so an empty one is enough. Every write but the period close is here.
    [Theory]
    [InlineData("/customers")]
    [InlineData("/deposits")]
    [InlineData("/withdrawals")]
    [InlineData("/transfers")]
    [InlineData("/journal-entries/6aa4c468-cdda-4555-9662-1be5baefe59e/reversal")]
    [InlineData("/accounts/6aa4c468-cdda-4555-9662-1be5baefe59e/close")]
    public async Task Write_WithoutOperator_Returns403(string path)
    {
        var client = fixture.CreateApiClientAs("analyst", "supervisor", "reporting");

        var response = await client.PostAsJsonAsync(path, new { }, Ct);

        await response.AssertProblemAsync(403, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task Deposit_AsOperator_Returns201()
    {
        var client = fixture.CreateApiClientAs("operator");
        var customer = await client.CreateCustomerAsync(Ct);

        var response = await client.PostDepositAsync(customer.AccountId, 10m, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    // A route that declares nothing falls back to Read, which every role has: enough for a GET, not for a write. This
    // finds a new write route left without its policy, which the lists above would not.
    [Fact]
    public void EveryWriteRoute_DeclaresItsPolicy()
    {
        var writes = fixture.ApiServices.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Any(m => m != HttpMethods.Get) == true)
            .ToList();

        Assert.NotEmpty(writes);
        Assert.All(writes, e => Assert.Contains(
            e.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy is not (null or CoreBankingPolicies.Read)));
    }

    // The answers have balances, names and CPFs: no cache, the browser's included, may keep a copy.
    [Theory]
    [InlineData("analyst", HttpStatusCode.OK)]
    [InlineData("nobody", HttpStatusCode.Forbidden)]
    public async Task Get_AnyAnswer_IsNotStored(string role, HttpStatusCode status)
    {
        var response = await fixture.CreateApiClientAs(role).GetAsync(AnyPeriod, Ct);

        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    // The compose and the load balancer check the health without credentials.
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task Health_WithoutToken_Returns200(string path)
    {
        var response = await fixture.CreateAnonymousApiClient().GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Without an issuer the API could not check any token: it stops at startup instead of answering 401 to everyone.
    // An issuer without https is accepted only when the configuration says so (the compose and Development).
    [Theory]
    [InlineData("", "Auth:Authority")]
    [InlineData("http://issuer.test/realms/core-banking", "Auth:RequireHttpsMetadata")]
    public void Startup_WithInvalidAuthority_Fails(string authority, string expectedInMessage)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("Auth:Authority", authority));

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(expectedInMessage, error.Message, StringComparison.Ordinal);
    }
}
