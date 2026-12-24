using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Credit.Application.Tests.Loans;

public sealed class PayInstallmentHandlerTests
{
    private static readonly DateOnly PaymentDate = new(2026, 4, 15);

    private readonly LoanTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Payment_PostsAndMarksPaid()
    {
        var contract = _context.AddActive();

        var view = await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);

        var call = Assert.Single(_context.Ledger.Calls);
        Assert.Equal($"loan-payment:{contract.Id}:1:2026-04-15", call.Key);
        Assert.Equal(PaymentDate, call.Request.BookingDate);
        Assert.Equal($"loan-{contract.Id}-1", call.Request.ExternalReference);
        Assert.Equal(
            [
                new LedgerPostingLine("4.1.1.000001", LedgerPostingSide.Debit, 100.10m),
                new LedgerPostingLine("1.6.1", LedgerPostingSide.Credit, 100.10m),
            ],
            call.Request.Lines);
        Assert.Equal(1, call.SavesBefore);

        Assert.Equal(InstallmentStatus.Paid, view.Installments[0].Status);
        Assert.Equal(PaymentDate, view.Installments[0].PaidOn);
        Assert.Equal(2, _context.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Payment_WithoutDate_UsesTodayInSaoPaulo()
    {
        var contract = _context.AddActive();

        var view = await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, null), Ct);

        Assert.Equal(LoanTestContext.Today, view.Installments[0].PaidOn);
    }

    // Same rule as the grant: a date already closed never reaches the pending state the resender would redate.
    [Fact]
    public async Task Payment_DateInClosedPeriod_ThrowsWithoutSavingOrPosting()
    {
        var contract = _context.AddActive();
        _context.Periods.ClosedThrough = new DateOnly(2026, 3, 31);

        var error = await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, new DateOnly(2026, 3, 31)), Ct));

        Assert.Equal("entry.booking_date_in_closed_period", error.Code);
        Assert.Equal(InstallmentStatus.Open, contract.Installments[0].Status);
        Assert.Empty(_context.Ledger.Calls);
        Assert.Equal(0, _context.UnitOfWork.SaveChangesCalls);
    }

    // An installment already paid, now with another amount and a closed date: the domain's error comes first.
    [Fact]
    public async Task Payment_DateInClosedPeriodOnPaidInstallment_ThrowsAlreadyPaid()
    {
        var contract = _context.AddActive();
        await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);
        _context.Periods.ClosedThrough = new DateOnly(2026, 4, 30);

        var error = await Assert.ThrowsAsync<CreditException>(
            () => _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 50.00m, PaymentDate), Ct));

        Assert.Equal("loan.installment_already_paid", error.Code);
    }

    [Fact]
    public async Task Payment_InsufficientBalance_IsRejectedAndInstallmentReopens()
    {
        var contract = _context.AddActive();
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("account.insufficient_balance"));

        var error = await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct));

        Assert.Equal("account.insufficient_balance", error.Code);
        Assert.Equal(InstallmentStatus.Open, contract.Installments[0].Status);
        Assert.Equal(2, _context.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Payment_LedgerUnavailable_LeavesPending()
    {
        var contract = _context.AddActive();
        _context.Ledger.FailNextWith(new TimeoutException());

        var view = await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);

        Assert.Equal(InstallmentStatus.PendingPosting, view.Installments[0].Status);
        Assert.Null(view.Installments[0].PaidOn);
    }

    // A repeat of the same payment, even with another date (a redated payment no longer has the requested one).
    [Fact]
    public async Task Payment_RepeatOfPaidInstallment_ReturnsCurrentStateWithoutPosting()
    {
        var contract = _context.AddActive();
        await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);

        var view = await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, null), Ct);

        Assert.Single(_context.Ledger.Calls);
        Assert.Equal(InstallmentStatus.Paid, view.Installments[0].Status);
        Assert.Equal(PaymentDate, view.Installments[0].PaidOn);
    }

    // The resender finishes it: the client only needs to know it is on its way.
    [Fact]
    public async Task Payment_RepeatOfPendingInstallment_ReturnsCurrentStateWithoutPosting()
    {
        var contract = _context.AddPendingPayment(PaymentDate);

        var view = await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);

        Assert.Empty(_context.Ledger.Calls);
        Assert.Equal(InstallmentStatus.PendingPosting, view.Installments[0].Status);
    }

    [Fact]
    public async Task Payment_PaidInstallmentWithOtherAmount_Throws()
    {
        var contract = _context.AddActive();
        await _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.10m, PaymentDate), Ct);

        var error = await Assert.ThrowsAsync<CreditException>(
            () => _context.Pay.HandleAsync(new PayInstallmentCommand(contract.Id, 1, 100.00m, PaymentDate), Ct));

        Assert.Equal("loan.installment_already_paid", error.Code);
        Assert.Single(_context.Ledger.Calls);
    }

    [Fact]
    public async Task Payment_UnknownContract_Throws()
    {
        var error = await Assert.ThrowsAsync<NotFoundException>(
            () => _context.Pay.HandleAsync(new PayInstallmentCommand(Guid.NewGuid(), 1, 100.10m, PaymentDate), Ct));

        Assert.Equal("Loan", error.Resource);
    }
}
