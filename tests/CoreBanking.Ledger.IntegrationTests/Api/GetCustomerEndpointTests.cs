using System.Net;
using System.Text.Json;

using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class GetCustomerEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Another customer is created too: the id, not the order, picks the answer.
    [Fact]
    public async Task Get_AsAnalyst_ReturnsSameItemAsList()
    {
        var document = TestCpf.Next();
        var tag = Guid.NewGuid().ToString("N");
        var created = await _client.CreateCustomerAsync($"Ana {tag}", document, Ct);
        await _client.CreateCustomerAsync($"Bruno {tag}", TestCpf.Next(), Ct);

        var response = await fixture.CreateApiClientAs("analyst").GetAsync($"/customers/{created.CustomerId}", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(document, body, StringComparison.Ordinal);
        using var customer = JsonDocument.Parse(body);
        using var list = JsonDocument.Parse(await _client.GetStringAsync($"/customers?search=Ana%20{tag}", Ct));
        var listed = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(listed.GetRawText(), customer.RootElement.GetRawText());
        Assert.Equal(created.AccountId, customer.RootElement.GetProperty("accountId").GetGuid());
    }

    [Fact]
    public async Task Get_UnknownCustomer_Returns404()
    {
        var response = await _client.GetAsync($"/customers/{Guid.NewGuid()}", Ct);

        await response.AssertProblemAsync(404, "customer.not_found", Ct);
    }
}
