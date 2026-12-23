using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Credit.IntegrationTests.Infrastructure;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Credit.IntegrationTests.Api;

// The tests share the database, so each one checks only its own contract and the change in the 1.6.1 balance.
[Collection(CreditCollection.Name)]
public sealed class LoanEndpointTests(CreditFixture fixture)
{
    private const string KeyHeader = "Idempotency-Key";

    private static readonly DateOnly Today = CreditClock.Today(TimeProvider.System);

    // The API writes enums as text.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = fixture.CreateApiClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PostLoan_Returns201Active_AndPostsToLedger()
    {
        var customer = await _client.CreateCustomerAsync(Ct);
        var before = await LoansReceivableAsync();

        var response = await _client.PostAsJsonAsync("/loans", Loan(customer.CustomerId), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var loan = await ReadLoanAsync(response);
        Assert.Equal(LoanStatus.Active, loan.Status);
        Assert.Equal(Today, loan.GrantDate);
        Assert.Equal([1, 2], loan.Installments.Select(i => i.Number));
        Assert.Equal(before + 300.30m, await LoansReceivableAsync());
    }

    [Fact]
    public async Task PostLoan_SameKeySameBody_ReturnsSameContract_PostsOnce()
    {
        var customer = await _client.CreateCustomerAsync(Ct);
        var before = await LoansReceivableAsync();
        var key = NewKey();

        var first = await PostAsync("/loans", Loan(customer.CustomerId), key);
        var second = await PostAsync("/loans", Loan(customer.CustomerId), key);

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal((await ReadLoanAsync(first)).Id, (await ReadLoanAsync(second)).Id);
        Assert.Equal(before + 300.30m, await LoansReceivableAsync());
    }

    [Fact]
    public async Task PostLoan_SameKeyDifferentBody_Returns422()
    {
        var customer = await _client.CreateCustomerAsync(Ct);
        var key = NewKey();
        await PostAsync("/loans", Loan(customer.CustomerId), key);

        var response = await PostAsync("/loans", Loan(customer.CustomerId, firstAmount: 100.00m, secondAmount: 200.30m), key);

        await response.AssertProblemAsync(422, "idempotency.key_reuse_mismatch", Ct);
    }

    [Fact]
    public async Task PostLoan_ScheduleMismatch_Returns422()
    {
        var customer = await _client.CreateCustomerAsync(Ct);

        var response = await _client.PostAsJsonAsync("/loans", Loan(customer.CustomerId, secondAmount: 200.00m), Ct);

        await response.AssertProblemAsync(422, "loan.schedule_mismatch", Ct);
    }

    [Fact]
    public async Task PostLoan_UnknownCustomer_Returns404()
    {
        var response = await _client.PostAsJsonAsync("/loans", Loan(Guid.NewGuid()), Ct);

        await response.AssertProblemAsync(404, "customer.not_found", Ct);
    }

    [Fact]
    public async Task Writes_WithoutKey_Return400()
    {
        var client = fixture.CreateApiClientWithoutKeys();

        var grant = await client.PostAsJsonAsync("/loans", Loan(Guid.NewGuid()), Ct);
        var payment = await client.PostAsJsonAsync($"/loans/{Guid.NewGuid()}/payments", Payment(1, 100.10m), Ct);

        await grant.AssertProblemAsync(400, "idempotency.key_required", Ct);
        await payment.AssertProblemAsync(400, "idempotency.key_required", Ct);
    }

    // The ledger refuses to credit a closed account. The repeat gets the same answer, without posting.
    [Fact]
    public async Task PostLoan_LedgerRejects_Returns422WithLedgerCode_AndRepeatGetsSameAnswer()
    {
        var customer = await _client.CreateCustomerAsync(Ct);
        (await _client.PostAsync($"/accounts/{customer.AccountId}/close", null, Ct)).EnsureSuccessStatusCode();
        var before = await LoansReceivableAsync();
        var key = NewKey();

        var first = await PostAsync("/loans", Loan(customer.CustomerId), key);
        var repeat = await PostAsync("/loans", Loan(customer.CustomerId), key);

        await first.AssertProblemAsync(422, "account.closed", Ct);
        await repeat.AssertProblemAsync(422, "account.closed", Ct);
        Assert.Equal(before, await LoansReceivableAsync());
    }

    [Fact]
    public async Task PostLoan_LedgerUnavailable_Returns202Pending()
    {
        var customer = await _client.CreateCustomerAsync(Ct);

        var response = await fixture.CreateApiClientWithLedgerUnavailable()
            .PostAsJsonAsync("/loans", Loan(customer.CustomerId), Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var loan = await ReadLoanAsync(response);
        Assert.Equal(LoanStatus.PendingGrant, loan.Status);
        Assert.Null(loan.GrantDate);
    }

    [Fact]
    public async Task PostPayment_Returns200Paid()
    {
        var loan = await GrantAsync();
        var before = await LoansReceivableAsync();

        var response = await _client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paid = (await ReadLoanAsync(response)).Installments.Single(i => i.Number == 1);
        Assert.Equal(InstallmentStatus.Paid, paid.Status);
        Assert.Equal(Today, paid.PaidOn);
        Assert.Equal(before - 100.10m, await LoansReceivableAsync());
    }

    // The grant put 300.30 in the customer's account; after withdrawing it, nothing is left for the installment.
    [Fact]
    public async Task PostPayment_InsufficientBalance_Returns422WithLedgerCode()
    {
        var customer = await _client.CreateCustomerAsync(Ct);
        var loan = await GrantAsync(customer.CustomerId);
        var withdrawal = await _client.PostAsJsonAsync(
            "/withdrawals", new { accountId = customer.AccountId, amount = 300.30m, externalReference = "EXT-LOAN" }, Ct);
        withdrawal.EnsureSuccessStatusCode();

        var response = await _client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);

        await response.AssertProblemAsync(422, "account.insufficient_balance", Ct);
    }

    // Each request has its own Idempotency-Key: the payment is recognized by its installment.
    [Fact]
    public async Task PostPayment_Repeat_Returns200SameState()
    {
        var loan = await GrantAsync();
        var before = await LoansReceivableAsync();

        var first = await _client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);
        var repeat = await _client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);

        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(Ct), await repeat.Content.ReadAsStringAsync(Ct));
        Assert.Equal(before - 100.10m, await LoansReceivableAsync());
    }

    [Fact]
    public async Task PostPayment_LedgerUnavailable_Returns202_AndRepeatReturns202()
    {
        var loan = await GrantAsync();
        var client = fixture.CreateApiClientWithLedgerUnavailable();

        var first = await client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);
        var repeat = await client.PostAsJsonAsync($"/loans/{loan.Id}/payments", Payment(1, 100.10m), Ct);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, repeat.StatusCode);
        Assert.Equal(
            InstallmentStatus.PendingPosting, (await ReadLoanAsync(repeat)).Installments.Single(i => i.Number == 1).Status);
    }

    [Fact]
    public async Task PostPayment_UnknownLoan_Returns404()
    {
        var response = await _client.PostAsJsonAsync($"/loans/{Guid.NewGuid()}/payments", Payment(1, 100.10m), Ct);

        await response.AssertProblemAsync(404, "loan.not_found", Ct);
    }

    // On today + 60: the first installment (today + 30) is overdue, the second (today + 120) is due in 60 days and the
    // third (today + 240) in 180.
    [Fact]
    public async Task GetLoans_ReturnsOutstandingWithBucketsAndCustomer()
    {
        var document = TestCpf.Next();
        var customer = await CreateCustomerAsync("Cliente Crédito", document);
        var response = await _client.PostAsJsonAsync("/loans", new
        {
            customerId = customer.CustomerId,
            principal = 600.60m,
            installments = new[]
            {
                new { dueDate = Today.AddDays(30), amount = 100.10m },
                new { dueDate = Today.AddDays(120), amount = 200.20m },
                new { dueDate = Today.AddDays(240), amount = 300.30m },
            },
        }, Ct);
        var loan = await ReadLoanAsync(response);

        var position = await FindPositionAsync(loan.Id, Today.AddDays(60));

        Assert.Equal(
            new LoanPositionView(
                loan.Id, customer.CustomerId, "Cliente Crédito", document, 600.60m, Today, 600.60m, 200.20m, 300.30m, 100.10m),
            position);
    }

    [Fact]
    public async Task GetLoans_WithoutAsOf_Returns400()
    {
        var response = await _client.GetAsync("/loans", Ct);

        await response.AssertProblemAsync(400, "request.invalid", Ct);
    }

    [Fact]
    public async Task GetLoans_InvalidPage_Returns422()
    {
        var response = await _client.GetAsync($"/loans?asOf={Today:O}&page=0", Ct);

        await response.AssertProblemAsync(422, "query.invalid_page", Ct);
    }

    private static object Loan(Guid customerId, decimal firstAmount = 100.10m, decimal secondAmount = 200.20m) => new
    {
        customerId,
        principal = 300.30m,
        installments = new[]
        {
            new { dueDate = Today.AddMonths(1), amount = firstAmount },
            new { dueDate = Today.AddMonths(2), amount = secondAmount },
        },
    };

    private static object Payment(int number, decimal amount) => new { number, amount };

    private static string NewKey() => Guid.NewGuid().ToString();

    private async Task<LoanView> GrantAsync(Guid? customerId = null)
    {
        var response = await _client.PostAsJsonAsync(
            "/loans", Loan(customerId ?? (await _client.CreateCustomerAsync(Ct)).CustomerId), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return await ReadLoanAsync(response);
    }

    private async Task<CustomerCreated> CreateCustomerAsync(string name, string document)
    {
        var response = await _client.PostAsJsonAsync("/customers", new { name, document }, Ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CustomerCreated>(Ct))!;
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(KeyHeader, key);

        return await _client.SendAsync(request, Ct);
    }

    private static async Task<LoanView> ReadLoanAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<LoanView>(Json, Ct))!;

    private async Task<decimal> LoansReceivableAsync() =>
        (await _client.GetFromJsonAsync<BalanceView>("/accounts/by-code/1.6.1/balance", Ct))!.Balance;

    // Other tests' contracts are in the same list, so the pages are read until this one appears.
    private async Task<LoanPositionView> FindPositionAsync(Guid contractId, DateOnly asOf)
    {
        for (var page = 1; ; page++)
        {
            var positions = (await _client.GetFromJsonAsync<List<LoanPositionView>>(
                $"/loans?asOf={asOf:O}&page={page}&pageSize=200", Json, Ct))!;

            if (positions.SingleOrDefault(p => p.ContractId == contractId) is { } found)
            {
                return found;
            }

            Assert.True(positions.Count == 200, $"Contract {contractId} is not in GET /loans.");
        }
    }
}
