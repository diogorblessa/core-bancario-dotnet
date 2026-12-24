using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Domain.Tests.Loans;

public class LoanContractTests
{
    private static readonly Guid CustomerId = Guid.NewGuid();
    private static readonly DateOnly GrantDate = new(2026, 9, 10);

    private static readonly ScheduledInstallment[] Schedule =
    [
        new(new DateOnly(2026, 10, 10), 400.00m),
        new(new DateOnly(2026, 11, 10), 400.00m),
        new(new DateOnly(2026, 12, 10), 200.00m),
    ];

    [Fact]
    public void Create_StartsPendingGrant_WithNumbersFromOne()
    {
        var loan = PendingLoan();

        Assert.NotEqual(Guid.Empty, loan.Id);
        Assert.Equal(CustomerId, loan.CustomerId);
        Assert.Equal("2.1.1.000001", loan.CustomerAccountCode);
        Assert.Equal(1000.00m, loan.Principal);
        Assert.Equal(GrantDate, loan.RequestedGrantDate);
        Assert.Equal(GrantDate, loan.GrantPostingDate);
        Assert.Null(loan.GrantDate);
        Assert.Equal(LoanStatus.PendingGrant, loan.Status);
        Assert.Equal("key-1", loan.RequestKey);
        Assert.Null(loan.RejectionCode);
        Assert.Equal("hash-1", loan.RequestHash);
        Assert.Equal([1, 2, 3], loan.Installments.Select(i => i.Number));
        Assert.Equal(Schedule, loan.Installments.Select(i => new ScheduledInstallment(i.DueDate, i.Amount)));
        Assert.All(loan.Installments, i => Assert.Equal(InstallmentStatus.Open, i.Status));
    }

    [Fact]
    public void Create_ScheduleSumDiffersFromPrincipal_Throws() =>
        AssertRejected("loan.schedule_mismatch", () => Create(1000.01m, Schedule));

    [Fact]
    public void Create_EmptySchedule_Throws() =>
        AssertRejected("loan.invalid_schedule", () => Create(1000.00m, []));

    [Fact]
    public void Create_MoreThanMaxInstallments_Throws() =>
        AssertRejected(
            "loan.invalid_schedule",
            () => Create(LoanContract.MaxInstallments + 1, MonthlySchedule(LoanContract.MaxInstallments + 1)));

    [Fact]
    public void Create_MaxInstallments_IsAccepted()
    {
        var loan = Create(LoanContract.MaxInstallments, MonthlySchedule(LoanContract.MaxInstallments));

        Assert.Equal(420, loan.Installments.Count);
    }

    [Theory]
    [InlineData("2026-11-10", "2026-10-10")]
    [InlineData("2026-10-10", "2026-10-10")]
    public void Create_DueDatesOutOfOrder_Throws(string first, string second) =>
        AssertRejected(
            "loan.invalid_schedule",
            () => Create(200.00m, [new(DateOnly.Parse(first), 100.00m), new(DateOnly.Parse(second), 100.00m)]));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_DueDateNotAfterGrant_Throws(int daysFromGrant) =>
        AssertRejected(
            "loan.invalid_schedule",
            () => Create(100.00m, [new(GrantDate.AddDays(daysFromGrant), 100.00m)]));

    // The installments add up to the principal in every case: only the amount itself is wrong.
    [Theory]
    [InlineData("0", "100")]
    [InlineData("-50", "150")]
    [InlineData("50.001", "49.999")]
    public void Create_NonPositiveOrThreeDecimalAmount_Throws(string first, string second)
    {
        var amounts = new[] { decimal.Parse(first, Invariant), decimal.Parse(second, Invariant) };

        AssertRejected(
            "loan.invalid_amount",
            () => Create(
                amounts.Sum(),
                [new(GrantDate.AddDays(30), amounts[0]), new(GrantDate.AddDays(60), amounts[1])]));
    }

    [Fact]
    public void Create_AmountAboveLargestStoredValue_Throws()
    {
        const decimal tooLarge = 100_000_000_000_000_000.00m;

        AssertRejected("loan.invalid_amount", () => Create(tooLarge, [new(GrantDate.AddDays(30), tooLarge)]));
    }

    [Fact]
    public void ConfirmGrant_ActivatesWithBookingDate()
    {
        var loan = PendingLoan();
        var bookingDate = GrantDate.AddDays(2);

        loan.ConfirmGrant(bookingDate);

        Assert.Equal(LoanStatus.Active, loan.Status);
        Assert.Equal(bookingDate, loan.GrantDate);
        Assert.Equal(GrantDate, loan.RequestedGrantDate);
    }

    [Fact]
    public void ConfirmGrant_WhenNotPending_Throws()
    {
        var loan = ActiveLoan();

        AssertRejected("loan.not_pending_grant", () => loan.ConfirmGrant(GrantDate));
    }

    [Fact]
    public void RejectGrant_SetsRejectedAndKeepsCode()
    {
        var loan = PendingLoan();

        loan.RejectGrant("account.closed");

        Assert.Equal(LoanStatus.Rejected, loan.Status);
        Assert.Equal("account.closed", loan.RejectionCode);
        Assert.Null(loan.GrantDate);
    }

    [Fact]
    public void RejectGrant_WhenNotPending_Throws()
    {
        var loan = ActiveLoan();

        AssertRejected("loan.not_pending_grant", () => loan.RejectGrant("account.closed"));
    }

    [Fact]
    public void RedateGrant_ChangesPostingDateOnly()
    {
        var loan = PendingLoan();
        var newDate = new DateOnly(2026, 10, 2);

        loan.RedateGrant(newDate);

        Assert.Equal(newDate, loan.GrantPostingDate);
        Assert.Equal(GrantDate, loan.RequestedGrantDate);
        Assert.Null(loan.GrantDate);
        Assert.Equal(LoanStatus.PendingGrant, loan.Status);
        Assert.Equal(Schedule.Select(s => s.DueDate), loan.Installments.Select(i => i.DueDate));
    }

    [Fact]
    public void RedateGrant_WhenNotPending_Throws()
    {
        var loan = ActiveLoan();

        AssertRejected("loan.not_pending_grant", () => loan.RedateGrant(GrantDate.AddDays(1)));
    }

    [Fact]
    public void StartPayment_MarksInstallmentPendingPosting()
    {
        var loan = ActiveLoan();
        var paymentDate = new DateOnly(2026, 10, 8);

        var installment = loan.StartPayment(1, 400.00m, paymentDate);

        Assert.Same(loan.Installments[0], installment);
        Assert.Equal(InstallmentStatus.PendingPosting, installment.Status);
        Assert.Equal(paymentDate, installment.PaymentPostingDate);
        Assert.Null(installment.PaidOn);
    }

    [Fact]
    public void StartPayment_WhenNotActive_Throws()
    {
        var loan = PendingLoan();

        AssertRejected("loan.not_active", () => loan.StartPayment(1, 400.00m, GrantDate));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    [InlineData(4)]
    public void StartPayment_NotNextOpen_Throws(int number)
    {
        var loan = ActiveLoan();

        AssertRejected("loan.installment_out_of_order", () => loan.StartPayment(number, 400.00m, GrantDate));
    }

    [Theory]
    [InlineData(399.99)]
    [InlineData(400.01)]
    public void StartPayment_DifferentAmount_Throws(double amount)
    {
        var loan = ActiveLoan();

        AssertRejected(
            "loan.partial_payment_not_supported", () => loan.StartPayment(1, (decimal)amount, GrantDate));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void StartPayment_WhileAnotherPending_Throws(int number)
    {
        var loan = ActiveLoan();
        loan.StartPayment(1, 400.00m, GrantDate);

        AssertRejected("loan.payment_pending", () => loan.StartPayment(number, 400.00m, GrantDate));
    }

    [Fact]
    public void StartPayment_BeforeGrantDate_Throws()
    {
        var loan = PendingLoan();
        loan.ConfirmGrant(GrantDate.AddDays(5));

        AssertRejected("loan.payment_before_grant", () => loan.StartPayment(1, 400.00m, GrantDate.AddDays(4)));
    }

    [Fact]
    public void StartPayment_AlreadyPaid_Throws()
    {
        var loan = ActiveLoan();
        Pay(loan, 1, GrantDate);

        AssertRejected("loan.installment_already_paid", () => loan.StartPayment(1, 400.00m, GrantDate));
    }

    // A settled contract is not active, but "already paid" is what tells the caller why.
    [Fact]
    public void StartPayment_AlreadyPaidOnSettledContract_ThrowsAlreadyPaid()
    {
        var loan = SettledLoan();

        AssertRejected("loan.installment_already_paid", () => loan.StartPayment(3, 200.00m, GrantDate));
    }

    [Fact]
    public void ConfirmPayment_MarksPaidWithBookingDate()
    {
        var loan = ActiveLoan();
        var bookingDate = new DateOnly(2026, 10, 9);
        loan.StartPayment(1, 400.00m, new DateOnly(2026, 10, 8));

        loan.ConfirmPayment(1, bookingDate);

        Assert.Equal(InstallmentStatus.Paid, loan.Installments[0].Status);
        Assert.Equal(bookingDate, loan.Installments[0].PaidOn);
        Assert.Equal(LoanStatus.Active, loan.Status);
    }

    [Fact]
    public void ConfirmPayment_LastInstallment_Settles()
    {
        var loan = SettledLoan();

        Assert.Equal(LoanStatus.Settled, loan.Status);
        Assert.All(loan.Installments, i => Assert.Equal(InstallmentStatus.Paid, i.Status));
    }

    [Fact]
    public void CancelPayment_ReopensInstallment()
    {
        var loan = ActiveLoan();
        loan.StartPayment(1, 400.00m, GrantDate);

        loan.CancelPayment(1);

        Assert.Equal(InstallmentStatus.Open, loan.Installments[0].Status);
        Assert.Null(loan.Installments[0].PaymentPostingDate);
        Assert.Equal(1, loan.StartPayment(1, 400.00m, GrantDate).Number);
    }

    [Fact]
    public void RedatePayment_ChangesPostingDateOnly()
    {
        var loan = ActiveLoan();
        var newDate = new DateOnly(2026, 11, 3);
        loan.StartPayment(1, 400.00m, new DateOnly(2026, 10, 8));

        loan.RedatePayment(1, newDate);

        var installment = loan.Installments[0];
        Assert.Equal(newDate, installment.PaymentPostingDate);
        Assert.Equal(InstallmentStatus.PendingPosting, installment.Status);
        Assert.Equal(new DateOnly(2026, 10, 10), installment.DueDate);
        Assert.Null(installment.PaidOn);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public void PaymentTransitions_WithoutPendingPayment_Throw(int number)
    {
        var loan = ActiveLoan();

        AssertRejected("loan.payment_not_pending", () => loan.ConfirmPayment(number, GrantDate));
        AssertRejected("loan.payment_not_pending", () => loan.CancelPayment(number));
        AssertRejected("loan.payment_not_pending", () => loan.RedatePayment(number, GrantDate));
    }

    [Fact]
    public void OutstandingAt_BeforeGrantOrPending_IsZero()
    {
        var pending = PendingLoan();
        var rejected = PendingLoan();
        rejected.RejectGrant("account.closed");
        var active = ActiveLoan();

        Assert.Equal(0m, pending.OutstandingAt(GrantDate));
        Assert.Equal(0m, rejected.OutstandingAt(GrantDate));
        Assert.Equal(0m, active.OutstandingAt(GrantDate.AddDays(-1)));
        Assert.Equal(1000.00m, active.OutstandingAt(GrantDate));
    }

    [Fact]
    public void OutstandingAt_IgnoresPaymentsAfterAsOf()
    {
        var loan = ActiveLoan();
        Pay(loan, 1, new DateOnly(2026, 10, 31));
        Pay(loan, 2, new DateOnly(2026, 11, 1));

        Assert.Equal(1000.00m, loan.OutstandingAt(new DateOnly(2026, 10, 30)));
        Assert.Equal(600.00m, loan.OutstandingAt(new DateOnly(2026, 10, 31)));
        Assert.Equal(200.00m, loan.OutstandingAt(new DateOnly(2026, 11, 1)));
    }

    [Fact]
    public void OutstandingAt_PendingPayment_StillCounts()
    {
        var loan = ActiveLoan();
        loan.StartPayment(1, 400.00m, new DateOnly(2026, 10, 8));

        Assert.Equal(1000.00m, loan.OutstandingAt(new DateOnly(2026, 10, 31)));
    }

    [Fact]
    public void AgingAt_SplitsInstallmentsByBucket()
    {
        var loan = Create(
            1111.00m,
            [
                new(new DateOnly(2026, 10, 15), 1.00m),
                new(new DateOnly(2026, 10, 31), 10.00m),
                new(new DateOnly(2026, 11, 30), 100.00m),
                new(new DateOnly(2027, 1, 29), 300.00m),
                new(new DateOnly(2027, 1, 30), 700.00m),
            ]);
        loan.ConfirmGrant(GrantDate);

        var aging = loan.AgingAt(new DateOnly(2026, 10, 31));

        Assert.Equal(new LoanAging(DueUpTo90Days: 410.00m, DueOver90Days: 700.00m, Overdue: 1.00m), aging);
        Assert.Equal(1111.00m, aging.Total);
    }

    [Fact]
    public void AgingAt_CountsOnlyInstallmentsUnpaidAtAsOf()
    {
        var loan = ActiveLoan();
        Pay(loan, 1, new DateOnly(2026, 10, 20));
        Pay(loan, 2, new DateOnly(2026, 11, 5));
        var asOf = new DateOnly(2026, 10, 31);

        var aging = loan.AgingAt(asOf);

        Assert.Equal(new LoanAging(DueUpTo90Days: 600.00m, DueOver90Days: 0m, Overdue: 0m), aging);
        Assert.Equal(loan.OutstandingAt(asOf), aging.Total);
    }

    [Fact]
    public void AgingAt_BeforeGrantOrPending_IsZero()
    {
        var zero = new LoanAging(0m, 0m, 0m);

        Assert.Equal(zero, PendingLoan().AgingAt(GrantDate));
        Assert.Equal(zero, ActiveLoan().AgingAt(GrantDate.AddDays(-1)));
    }

    // asOf comes from the query string: the largest date must not overflow the 90-day arithmetic.
    [Fact]
    public void AgingAt_LargestDate_DoesNotOverflow() =>
        Assert.Equal(1000.00m, ActiveLoan().AgingAt(DateOnly.MaxValue).Overdue);

    private static readonly IFormatProvider Invariant = System.Globalization.CultureInfo.InvariantCulture;

    private static LoanContract Create(decimal principal, IReadOnlyList<ScheduledInstallment> schedule) =>
        LoanContract.Create(CustomerId, "2.1.1.000001", principal, GrantDate, schedule, "key-1", "hash-1");

    private static LoanContract PendingLoan() => Create(1000.00m, Schedule);

    // One installment of 1.00 a month, so the principal equals the count.
    private static ScheduledInstallment[] MonthlySchedule(int count) =>
        [.. Enumerable.Range(1, count).Select(month => new ScheduledInstallment(GrantDate.AddMonths(month), 1.00m))];

    private static LoanContract ActiveLoan()
    {
        var loan = PendingLoan();
        loan.ConfirmGrant(GrantDate);
        return loan;
    }

    private static LoanContract SettledLoan()
    {
        var loan = ActiveLoan();
        Pay(loan, 1, GrantDate);
        Pay(loan, 2, GrantDate);
        Pay(loan, 3, GrantDate);
        return loan;
    }

    private static void Pay(LoanContract loan, int number, DateOnly date)
    {
        loan.StartPayment(number, loan.Installments[number - 1].Amount, date);
        loan.ConfirmPayment(number, date);
    }

    private static void AssertRejected(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<CreditException>(action).Code);
}
