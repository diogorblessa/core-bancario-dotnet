using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// An investigation starts from what the client knows (its Idempotency-Key) or from a journal entry id:
// the logs must lead from one to the other, inside the same request.
[Collection(SqlServerCollection.Name)]
public sealed class LoggingTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_Deposit_LogsEntryWithKeyAndRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = Guid.NewGuid().ToString();

        var response = await PostAsync("/deposits", new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-LOG" }, key, ct);
        var posted = await response.Content.ReadFromJsonAsync<PostingResult>(ct);

        var entryLog = Assert.Single(Records(), r => Value(r, "JournalEntryId") == posted!.JournalEntryId.ToString());
        Assert.Equal(LogLevel.Information, entryLog.Level);
        Assert.Equal(key, ScopeValue(entryLog, "IdempotencyKey"));
        Assert.NotNull(ScopeValue(entryLog, "RequestId"));

        var commitLog = Assert.Single(Records(), r => ScopeValue(r, "IdempotencyKey") == key && Value(r, "StatusCode") != null);
        Assert.Equal("201", Value(commitLog, "StatusCode"));
    }

    [Fact]
    public async Task Post_Rejected_LogsCodeWithRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var key = Guid.NewGuid().ToString();

        var response = await PostAsync("/withdrawals", new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-LOG" }, key, ct);

        await response.AssertProblemAsync(422, "account.insufficient_balance", ct);
        // Logged after the exception left the operation's scope, so the key is a field of the message itself.
        var rejectionLog = Assert.Single(Records(), r => Value(r, "ErrorCode") != null && Value(r, "IdempotencyKey") == key);
        Assert.Equal("account.insufficient_balance", Value(rejectionLog, "ErrorCode"));
        Assert.Equal("422", Value(rejectionLog, "StatusCode"));
        Assert.NotNull(ScopeValue(rejectionLog, "RequestId"));
    }

    private IReadOnlyList<FakeLogRecord> Records() => fixture.ApiServices.GetFakeLogCollector().GetSnapshot();

    private Task<HttpResponseMessage> PostAsync(string path, object body, string key, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);

        return _client.SendAsync(request, ct);
    }

    // A field of the message itself, such as {JournalEntryId}.
    private static string? Value(FakeLogRecord record, string name) => record.GetStructuredStateValue(name);

    // A field of an enclosing scope, such as the request's RequestId.
    private static string? ScopeValue(FakeLogRecord record, string name) =>
        record.Scopes
            .OfType<IEnumerable<KeyValuePair<string, object?>>>()
            .SelectMany(scope => scope)
            .Where(pair => pair.Key == name)
            .Select(pair => pair.Value?.ToString())
            .FirstOrDefault();
}
