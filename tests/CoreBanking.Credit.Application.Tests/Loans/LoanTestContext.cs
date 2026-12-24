using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Application.Tests.Fakes;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Customers;
using CoreBanking.Ledger.Contracts.Postings;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CoreBanking.Credit.Application.Tests.Loans;

// The handlers over fakes, with one customer. Today is 2026-04-20 in Sao Paulo.
internal sealed class LoanTestContext
{
    public static readonly DateOnly Today = new(2026, 4, 20);

    public static readonly DateOnly GrantDate = new(2026, 3, 10);

    public static readonly CustomerSummary Customer = new(Guid.NewGuid(), "Ana", "12345678909", "4.1.1.000001");

    public static readonly IReadOnlyList<ScheduledInstallment> Schedule =
        [new(new DateOnly(2026, 5, 10), 100.10m), new(new DateOnly(2026, 6, 10), 200.20m)];

    public LoanTestContext()
    {
        Ledger = new FakeLedgerPostingService(UnitOfWork);

        // 01:00 UTC of the next day is still 22:00 of Today in Sao Paulo.
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 4, 21, 1, 0, 0, TimeSpan.Zero));

        Grant = new GrantLoanHandler(
            Contracts, UnitOfWork, Locks, new FakeCustomerLookup(Customer), Periods, Ledger, time,
            NullLogger<GrantLoanHandler>.Instance);
        Pay = new PayInstallmentHandler(
            Contracts, UnitOfWork, Locks, Periods, Ledger, time, NullLogger<PayInstallmentHandler>.Instance);
        Resend = new ResendPendingPostingsHandler(
            Contracts, UnitOfWork, Locks, Ledger, time, NullLogger<ResendPendingPostingsHandler>.Instance);
    }

    public InMemoryLoanContractRepository Contracts { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeAccountingPeriodLookup Periods { get; } = new();

    public FakeLoanLock Locks { get; } = new();

    public FakeLedgerPostingService Ledger { get; }

    public GrantLoanHandler Grant { get; }

    public PayInstallmentHandler Pay { get; }

    public ResendPendingPostingsHandler Resend { get; }

    public static GrantLoanCommand GrantCommand(DateOnly? grantDate = null, string key = "key-1", string hash = "hash-1") =>
        new(key, hash, Customer.Id, 300.30m, grantDate, Schedule);

    public static LedgerRejectedException Rejected(string code) => new(code, "Refused by the ledger.");

    // Saved directly, without going through the ledger.
    public LoanContract AddPendingGrant(string key = "key-1")
    {
        var contract = LoanContract.Create(
            Customer.Id, Customer.AccountCode, 300.30m, GrantDate, Schedule, key, "hash-1");
        Contracts.Add(contract);

        return contract;
    }

    public LoanContract AddActive()
    {
        var contract = AddPendingGrant();
        contract.ConfirmGrant(GrantDate);

        return contract;
    }

    public LoanContract AddPendingPayment(DateOnly paymentDate)
    {
        var contract = AddActive();
        contract.StartPayment(1, 100.10m, paymentDate);

        return contract;
    }
}
