using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class IdempotencyTests(SqlServerFixture fixture)
{
    private const string KeyHeader = "Idempotency-Key";

    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_WithoutKey_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = fixture.CreateApiClientWithoutKeys();

        var response = await client.PostAsJsonAsync(
            "/customers", new { name = "Cliente Fictício", document = TestCpf.Next() }, ct);

        await response.AssertProblemAsync(400, "idempotency.key_required", ct);
    }

    [Fact]
    public async Task Post_WithTooLongKey_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await PostAsync("/deposits", Deposit(customer.AccountId, 100m), new string('k', 101), ct);

        await response.AssertProblemAsync(400, "idempotency.invalid_key", ct);
    }

    // Reserved for the other modules' in-process calls.
    [Fact]
    public async Task Post_WithModuleKeyPrefix_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await PostAsync("/deposits", Deposit(customer.AccountId, 100m), $"module:{NewKey()}", ct);

        await response.AssertProblemAsync(400, "idempotency.invalid_key", ct);
        Assert.Equal("0.00", await BalanceAsync(customer.AccountId, ct));
    }

    [Fact]
    public async Task SameKeySameBody_ReturnsOriginalResponse_AndPostsOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();

        var first = await PostAsync("/deposits", Deposit(customer.AccountId, 100m), key, ct);
        var second = await PostAsync("/deposits", Deposit(customer.AccountId, 100m), key, ct);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(ct), await second.Content.ReadAsStringAsync(ct));
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal("true", Assert.Single(second.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal("100.00", await BalanceAsync(customer.AccountId, ct));
    }

    [Fact]
    public async Task SameKeyDifferentBody_Returns422()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();
        await PostAsync("/deposits", Deposit(customer.AccountId, 100m), key, ct);

        var response = await PostAsync("/deposits", Deposit(customer.AccountId, 50m), key, ct);

        await response.AssertProblemAsync(422, "idempotency.key_reuse_mismatch", ct);
        Assert.Equal("100.00", await BalanceAsync(customer.AccountId, ct));
    }

    // Review focus 2: the same body sent to another route is another request, because the hash includes the route.
    [Fact]
    public async Task SameKeyDifferentEndpoint_Returns422()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();
        await PostAsync("/deposits", Deposit(customer.AccountId, 100m), key, ct);

        var response = await PostAsync("/withdrawals", Deposit(customer.AccountId, 100m), key, ct);

        await response.AssertProblemAsync(422, "idempotency.key_reuse_mismatch", ct);
        Assert.Equal("100.00", await BalanceAsync(customer.AccountId, ct));
    }

    // The hash uses the path as sent, not the route template, so reversing another entry is not a replay.
    [Fact]
    public async Task SameKeyDifferentPathId_Returns422()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var firstDeposit = await _client.DepositAsync(customer.AccountId, 100m, ct);
        var secondDeposit = await _client.DepositAsync(customer.AccountId, 50m, ct);
        var key = NewKey();
        await PostAsync($"/journal-entries/{firstDeposit.JournalEntryId}/reversal", null, key, ct);

        var response = await PostAsync($"/journal-entries/{secondDeposit.JournalEntryId}/reversal", null, key, ct);

        await response.AssertProblemAsync(422, "idempotency.key_reuse_mismatch", ct);
    }

    // Only 2xx responses are saved, so a request that failed runs again when sent with the same key.
    [Fact]
    public async Task FailedRequest_RunsAgainWithSameKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();
        var failed = await PostAsync("/withdrawals", Deposit(customer.AccountId, 30m), key, ct);
        await failed.AssertProblemAsync(422, "account.insufficient_balance", ct);
        await _client.DepositAsync(customer.AccountId, 100m, ct);

        var retried = await PostAsync("/withdrawals", Deposit(customer.AccountId, 30m), key, ct);

        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.Equal("70.00", await BalanceAsync(customer.AccountId, ct));
    }

    [Fact]
    public async Task ParallelRequestsSameKey_PostOnlyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => PostAsync("/deposits", Deposit(customer.AccountId, 100m), key, ct)));

        await AssertOneExecutionAsync(responses, HttpStatusCode.Created, ct);
        Assert.Equal("100.00", await BalanceAsync(customer.AccountId, ct));
    }

    // Without the key lock, the copies that wait for the first one fail with customer.document_already_registered.
    [Fact]
    public async Task ParallelCreateCustomerSameKey_ExecutesOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var body = new { name = "Cliente Fictício", document = TestCpf.Next() };
        var key = NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync("/customers", body, key, ct)));

        await AssertOneExecutionAsync(responses, HttpStatusCode.Created, ct);
    }

    // Without the key lock, the copies that wait for the first one fail with account.already_closed.
    [Fact]
    public async Task ParallelCloseAccountSameKey_ExecutesOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = NewKey();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => PostAsync($"/accounts/{customer.AccountId}/close", null, key, ct)));

        await AssertOneExecutionAsync(responses, HttpStatusCode.NoContent, ct);
    }

    // Routing ignores case, so the hash does too: the same entry written in upper case is the same request.
    [Fact]
    public async Task SameKeyPathInOtherCase_Replays()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var deposit = await _client.DepositAsync(customer.AccountId, 100m, ct);
        var key = NewKey();
        await PostAsync($"/journal-entries/{deposit.JournalEntryId}/reversal", null, key, ct);

        var response = await PostAsync($"/JOURNAL-ENTRIES/{deposit.JournalEntryId.ToString().ToUpperInvariant()}/reversal", null, key, ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Idempotent-Replayed")));
    }

    [Fact]
    public async Task Post_WithTwoKeys_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/deposits");
        request.Content = JsonContent.Create(Deposit(customer.AccountId, 100m));
        request.Headers.Add(KeyHeader, [NewKey(), NewKey()]);

        var response = await _client.SendAsync(request, ct);

        await response.AssertProblemAsync(400, "idempotency.invalid_key", ct);
    }

    // Exactly one copy ran the operation; the others replayed its response.
    private static async Task AssertOneExecutionAsync(
        HttpResponseMessage[] responses, HttpStatusCode expected, CancellationToken ct)
    {
        Assert.All(responses, r => Assert.Equal(expected, r.StatusCode));
        Assert.Single(responses, r => !r.Headers.Contains("Idempotent-Replayed"));
        var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync(ct)));
        Assert.Single(bodies.Distinct());
    }

    // Keys are compared byte for byte, like the lock taken on them: "Key-A" and "key-a" are two operations.
    [Fact]
    public async Task KeysDifferingOnlyInCase_AreDifferentKeys()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = $"Key-{Guid.NewGuid():N}".ToUpperInvariant();

        var first = await PostAsync("/deposits", Deposit(customer.AccountId, 10m), key, ct);
        var second = await PostAsync("/deposits", Deposit(customer.AccountId, 10m), key.ToLowerInvariant(), ct);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.False(second.Headers.Contains(IdempotentResponse.ReplayedHeader));
        Assert.Equal("20.00", await BalanceAsync(customer.AccountId, ct));
    }

    private static string NewKey() => Guid.NewGuid().ToString();

    // Same shape for deposits and withdrawals, so one body can be sent to both routes.
    private static object Deposit(Guid accountId, decimal amount) =>
        new { accountId, amount, externalReference = "EXT-IDEMPOTENCY" };

    private async Task<HttpResponseMessage> PostAsync(string path, object? body, string key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Content = body is null ? null : JsonContent.Create(body);
        request.Headers.Add(KeyHeader, key);

        return await _client.SendAsync(request, ct);
    }

    private async Task<string> BalanceAsync(Guid accountId, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/accounts/{accountId}/balance", ct));

        return json.RootElement.GetProperty("balance").GetRawText();
    }
}
