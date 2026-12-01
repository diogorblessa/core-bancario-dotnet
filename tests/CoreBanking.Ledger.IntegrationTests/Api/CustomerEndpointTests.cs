using System.Net;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class CustomerEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_Customer_Returns201WithCustomerAccount()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.PostAsJsonAsync(
            "/customers", new { name = "Cliente Fictício", document = TestCpf.Next() }, ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<CustomerCreated>(ct);
        Assert.NotEqual(Guid.Empty, created!.CustomerId);
        Assert.NotEqual(Guid.Empty, created.AccountId);
        Assert.StartsWith($"{ChartOfAccounts.CustomerDepositsPrefix}.", created.AccountCode, StringComparison.Ordinal);
    }

    // Without this check, CpfNumber.Parse(null) throws NullReferenceException and the API answers 500.
    [Fact]
    public async Task Post_CustomerWithoutDocument_Returns422WithCode()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.PostAsJsonAsync("/customers", new { name = "Cliente Fictício" }, ct);

        await response.AssertProblemAsync(422, "customer.document_required", ct);
    }
}
