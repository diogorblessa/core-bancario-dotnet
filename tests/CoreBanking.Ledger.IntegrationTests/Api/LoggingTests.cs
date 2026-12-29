using System.Globalization;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Customers;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.IdentityModel.Tokens;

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

    // Who booked it: the person (sub) and the application the person or the machine used (azp).
    [Fact]
    public async Task Deposit_LogsUserAndClientInScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var client = fixture.CreateApiClient().WithToken(
            TestTokens.Create(TestTokens.LedgerAudience, ["operator"], subject: "user-42", clientId: "client-42"));

        var posted = await client.DepositAsync(customer.AccountId, 10m, ct);

        var entryLog = Assert.Single(Records(), r => Value(r, "JournalEntryId") == posted.JournalEntryId.ToString());
        Assert.Equal("user-42", ScopeValue(entryLog, "UserId"));
        Assert.Equal("client-42", ScopeValue(entryLog, "ClientId"));
    }

    // Who read, who was refused and who asked for something the domain rejects: one line per request, whatever the answer.
    [Theory]
    [InlineData("GET", "/periods/2999-12", "analyst", 200)]
    [InlineData("POST", "/deposits", "analyst", 403)]
    [InlineData("GET", "/accounts/6aa4c468-cdda-4555-9662-1be5baefe59e/balance", "analyst", 404)]
    [InlineData("POST", "/periods/2999-12/close", "supervisor", 422)]
    public async Task AuthenticatedRequest_LogsWhoAskedAndTheAnswer(string method, string path, string role, int status)
    {
        var ct = TestContext.Current.CancellationToken;
        var user = $"user-{Guid.NewGuid():N}";
        var client = fixture.CreateApiClient().WithToken(
            TestTokens.Create(TestTokens.LedgerAudience, [role], subject: user, clientId: "client-42"));

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), ct);

        Assert.Equal(status, (int)response.StatusCode);
        var requestLog = Assert.Single(Records(), r => Value(r, "UserId") == user);
        Assert.Equal(LogLevel.Information, requestLog.Level);
        Assert.Equal("client-42", Value(requestLog, "ClientId"));
        Assert.Equal(method, Value(requestLog, "Method"));
        Assert.Equal(path, Value(requestLog, "Path"));
        Assert.Equal(status.ToString(CultureInfo.InvariantCulture), Value(requestLog, "StatusCode"));
    }

    // The client gets a 401 and at most a short reason in WWW-Authenticate. The full error (an expired token, or the
    // issuer's keys out of reach) is in the log.
    [Fact]
    public async Task Get_WithRefusedToken_LogsReason()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = fixture.CreateApiClient().WithToken(
            TestTokens.Create(TestTokens.LedgerAudience, TestTokens.AllRoles, lifetime: TimeSpan.FromMinutes(-10)));

        var response = await client.GetAsync("/periods/2998-07", ct);

        await response.AssertProblemAsync(401, "auth.unauthenticated", ct);
        Assert.Contains(Records(), r =>
            r.Exception is SecurityTokenExpiredException && ScopeValue(r, "RequestPath") == "/periods/2998-07");
    }

    // The CPF stays out of the logs, also when someone types it in the search: the URL of a GET is easy to log by accident.
    [Fact]
    public async Task CreateAndListCustomers_NeverLogDocument()
    {
        var ct = TestContext.Current.CancellationToken;
        var document = TestCpf.Next();
        var formatted = $"{document[..3]}.{document[3..6]}.{document[6..9]}-{document[9..]}";
        var name = $"Cliente Log {Guid.NewGuid():N}";
        await _client.CreateCustomerAsync(name, document, ct);

        foreach (var search in new[] { name, document, formatted })
        {
            var response = await _client.GetAsync($"/customers?search={Uri.EscapeDataString(search)}", ct);
            response.EnsureSuccessStatusCode();
        }

        var records = Records();
        Assert.NotEmpty(records);
        Assert.DoesNotContain(records, r => AllText(r).Contains(document, StringComparison.Ordinal));
        Assert.DoesNotContain(records, r => AllText(r).Contains(formatted, StringComparison.Ordinal));
    }

    // Two requests with the same CPF pass the check together, and the unique index stops the second. SQL Server puts the
    // duplicate value in the error message.
    [Fact]
    public async Task RegisterSameDocumentAtOnce_NeverLogsDocument()
    {
        var ct = TestContext.Current.CancellationToken;
        var document = CpfNumber.Parse(TestCpf.Next());
        await using var first = fixture.ApiServices.CreateAsyncScope();
        await using var second = fixture.ApiServices.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente A", document));
        second.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente B", document));

        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct));

        Assert.Equal("customer.document_already_registered", ex.Code);
        Assert.DoesNotContain(Records(), r => AllText(r).Contains(document.Value, StringComparison.Ordinal));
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

    // Everything the console formatter writes: the message, its fields, the exception and the scopes.
    private static string AllText(FakeLogRecord record) =>
        string.Join(
            '\n',
            [
                record.Message,
                record.Exception?.ToString(),
                .. record.StructuredState?.Select(pair => pair.Value) ?? [],
                .. record.Scopes
                    .OfType<IEnumerable<KeyValuePair<string, object?>>>()
                    .SelectMany(scope => scope)
                    .Select(pair => pair.Value?.ToString()),
            ]);
}
