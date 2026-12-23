using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Application.Tests.Fakes;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Customers;

namespace CoreBanking.Credit.Application.Tests.Loans;

public sealed class GetLoansHandlerTests
{
    private static readonly DateOnly GrantDate = new(2026, 3, 10);

    private static readonly CustomerSummary Ana = new(Guid.NewGuid(), "Ana", "12345678909", "4.1.1.000001");

    private static readonly CustomerSummary Bruno = new(Guid.NewGuid(), "Bruno", "98765432100", "4.1.1.000002");

    private readonly InMemoryLoanContractRepository _contracts = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GetLoansHandler Handler => new(_contracts, new FakeCustomerLookup(Ana, Bruno));

    // On 2026-05-20: the first installment is overdue, the second is due in 21 days, the third in 143.
    [Fact]
    public async Task Get_ReturnsPositionWithBucketsAndCustomer()
    {
        var contract = Active(Ana, [
            new(new DateOnly(2026, 4, 10), 100.00m),
            new(new DateOnly(2026, 6, 10), 200.00m),
            new(new DateOnly(2026, 10, 10), 300.00m)]);

        var position = Assert.Single(await Handler.HandleAsync(new GetLoansQuery(new DateOnly(2026, 5, 20)), Ct));

        Assert.Equal(
            new LoanPositionView(
                contract.Id, Ana.Id, "Ana", "12345678909", 600.00m, GrantDate, 600.00m, 200.00m, 300.00m, 100.00m),
            position);
    }

    [Fact]
    public async Task Get_EachContractHasItsOwnCustomer()
    {
        var ana = Active(Ana, [new(GrantDate.AddMonths(1), 100.00m)]);
        var bruno = Active(Bruno, [new(GrantDate.AddMonths(1), 100.00m)]);

        var positions = await Handler.HandleAsync(new GetLoansQuery(GrantDate), Ct);

        Assert.Equal("Ana", positions.Single(p => p.ContractId == ana.Id).CustomerName);
        Assert.Equal("Bruno", positions.Single(p => p.ContractId == bruno.Id).CustomerName);
    }

    [Theory]
    [InlineData(0, 50, "query.invalid_page")]
    [InlineData(int.MaxValue, 200, "query.invalid_page")]
    [InlineData(1, 0, "query.invalid_page_size")]
    [InlineData(1, 201, "query.invalid_page_size")]
    public async Task Get_InvalidPaging_Throws(int page, int pageSize, string code)
    {
        var error = await Assert.ThrowsAsync<CreditException>(
            () => Handler.HandleAsync(new GetLoansQuery(GrantDate, page, pageSize), Ct));

        Assert.Equal(code, error.Code);
    }

    private LoanContract Active(CustomerSummary customer, IReadOnlyList<ScheduledInstallment> schedule)
    {
        var contract = LoanContract.Create(
            customer.Id, customer.AccountCode, schedule.Sum(s => s.Amount), GrantDate, schedule, Guid.NewGuid().ToString(), "hash");
        contract.ConfirmGrant(GrantDate);
        _contracts.Add(contract);

        return contract;
    }
}
