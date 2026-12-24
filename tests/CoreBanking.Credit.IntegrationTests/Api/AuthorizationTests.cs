using System.Net;
using System.Net.Http.Json;

using CoreBanking.Credit.IntegrationTests.Infrastructure;
using CoreBanking.Ledger.IntegrationTests.Api;

namespace CoreBanking.Credit.IntegrationTests.Api;

[Collection(CreditCollection.Name)]
public sealed class AuthorizationTests(CreditFixture fixture)
{
    private const string Loans = "/loans?asOf=2026-06-30";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // GET /loans has the full CPF of every borrower: only the regulatory worker's role reads it, not even the supervisor.
    [Theory]
    [InlineData("analyst")]
    [InlineData("supervisor")]
    [InlineData("operator")]
    public async Task GetLoans_WithoutReporting_Returns403(string role)
    {
        var response = await fixture.CreateApiClientAs(role).GetAsync(Loans, Ct);

        await response.AssertProblemAsync(403, "auth.forbidden", Ct);
    }

    [Fact]
    public async Task GetLoans_AsReporting_Returns200()
    {
        var response = await fixture.CreateApiClientAs("reporting").GetAsync(Loans, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/loans")]
    [InlineData("/loans/6aa4c468-cdda-4555-9662-1be5baefe59e/payments")]
    public async Task Write_WithoutOperator_Returns403(string path)
    {
        var client = fixture.CreateApiClientAs("analyst", "supervisor", "reporting");

        var response = await client.PostAsJsonAsync(path, new { }, Ct);

        await response.AssertProblemAsync(403, "auth.forbidden", Ct);
    }
}
