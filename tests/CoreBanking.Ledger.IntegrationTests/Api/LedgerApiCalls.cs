using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Setup steps shared by the endpoint tests, each done through the API itself.
internal static class LedgerApiCalls
{
    public static Task<CustomerCreated> CreateCustomerAsync(this HttpClient client, CancellationToken ct) =>
        client.CreateCustomerAsync("Cliente Fictício", TestCpf.Next(), ct);

    public static async Task<CustomerCreated> CreateCustomerAsync(
        this HttpClient client, string name, string document, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/customers", new { name, document }, ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CustomerCreated>(ct))!;
    }

    public static Task<HttpResponseMessage> PostDepositAsync(
        this HttpClient client, Guid accountId, decimal amount, CancellationToken ct) =>
        client.PostAsJsonAsync("/deposits", new { accountId, amount, externalReference = "EXT-API" }, ct);

    public static async Task<PostingResult> DepositAsync(
        this HttpClient client, Guid accountId, decimal amount, CancellationToken ct)
    {
        var response = await client.PostDepositAsync(accountId, amount, ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PostingResult>(ct))!;
    }

    // Every error is a ProblemDetails with a stable "code" that clients can switch on.
    public static async Task AssertProblemAsync(
        this HttpResponseMessage response, int status, string code, CancellationToken ct)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        Assert.Equal(code, problem!.Extensions["code"]?.ToString());
    }
}
