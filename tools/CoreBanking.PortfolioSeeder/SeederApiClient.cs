using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CoreBanking.PortfolioSeeder;

public sealed record CreatedCustomer(Guid CustomerId, Guid AccountId);

public sealed class SeederApiException(string message) : Exception(message);

// One method per write the seeder makes. Each sends a fixed Idempotency-Key: a rerun gets the first answer back
// instead of a second customer, deposit or loan.
public sealed class SeederApiClient(HttpClient http)
{
    public async Task<CreatedCustomer> CreateCustomerAsync(string key, PlannedCustomer customer, CancellationToken ct)
    {
        using var response = await PostAsync("/customers", key, new { customer.Name, customer.Document }, ct);
        await EnsureStatusAsync(response, HttpStatusCode.Created, $"customer {customer.Number}", ct);

        return await ReadAsync<CreatedCustomer>(response, ct);
    }

    public async Task DepositAsync(string key, Guid accountId, PlannedDeposit deposit, CancellationToken ct)
    {
        var body = new
        {
            AccountId = accountId,
            deposit.Amount,
            deposit.BookingDate,
            ExternalReference = key,
            Description = "Seed deposit",
        };
        using var response = await PostAsync("/deposits", key, body, ct);
        await EnsureStatusAsync(response, HttpStatusCode.Created, $"deposit {deposit.Number}", ct);
    }

    // 201 means the ledger posted the grant. 202 means it is still pending: the payments would be refused, so stop.
    public async Task<Guid> GrantLoanAsync(string key, Guid customerId, PlannedLoan loan, CancellationToken ct)
    {
        var body = new { CustomerId = customerId, loan.Principal, loan.GrantDate, loan.Installments };
        using var response = await PostAsync("/loans", key, body, ct);
        await EnsureStatusAsync(response, HttpStatusCode.Created, $"loan {loan.Number}", ct);

        return (await ReadAsync<LoanId>(response, ct)).Id;
    }

    public async Task PayAsync(string key, Guid loanId, PlannedPayment payment, CancellationToken ct)
    {
        var body = new { Number = payment.InstallmentNumber, payment.Amount, payment.PaymentDate };
        using var response = await PostAsync($"/loans/{loanId}/payments", key, body, ct);
        await EnsureStatusAsync(
            response, HttpStatusCode.OK, $"payment of installment {payment.InstallmentNumber} of loan {payment.LoanNumber}", ct);
    }

    // A period closed earlier (by a previous run or by hand) counts as done.
    public async Task ClosePeriodAsync(string key, string period, CancellationToken ct)
    {
        using var response = await PostAsync($"/periods/{period}/close", key, body: null, ct);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity
            && await ReadCodeAsync(response, ct) == "period.already_closed")
        {
            return;
        }

        await EnsureStatusAsync(response, HttpStatusCode.OK, $"closing {period}", ct);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string key, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Idempotency-Key", key);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonSerializerOptions.Web);
        }

        return await http.SendAsync(request, ct);
    }

    private static async Task EnsureStatusAsync(
        HttpResponseMessage response, HttpStatusCode expected, string operation, CancellationToken ct)
    {
        if (response.StatusCode == expected)
        {
            return;
        }

        var hint = response.StatusCode == HttpStatusCode.Accepted
            ? " The ledger has not confirmed it yet: run the seeder again in a minute."
            : string.Empty;
        var body = await response.Content.ReadAsStringAsync(ct);

        throw new SeederApiException(
            $"{operation}: expected {(int)expected}, got {(int)response.StatusCode}.{hint} {body}".TrimEnd());
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct) =>
        await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, ct)
        ?? throw new SeederApiException($"Empty response from {response.RequestMessage?.RequestUri}.");

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record LoanId(Guid Id);
}
