using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Application.Tests.Loans;

public sealed class ResendPendingPostingsHandlerTests
{
    private static readonly DateOnly PaymentDate = new(2026, 3, 25);

    private readonly LoanTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A contract held by a request for longer than the lock's wait is left for the next cycle. Before, the conflict
    // stopped the whole cycle, and every contract after it waited too.
    [Fact]
    public async Task Resend_ContractLockedTooLong_SkipsItAndResendsTheOthers()
    {
        var busy = _context.AddPendingGrant("key-1");
        var free = _context.AddPendingGrant("key-2");
        _context.Locks.BusyName = $"loan:{busy.Id}";

        var posted = await _context.Resend.HandleAsync(Ct);

        Assert.Equal(1, posted);
        Assert.Equal(LoanStatus.PendingGrant, busy.Status);
        Assert.Equal(LoanStatus.Active, free.Status);
    }

    [Fact]
    public async Task Resend_CompletesPendingWithSameKey()
    {
        _context.Ledger.FailNextWith(new TimeoutException());
        var view = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(LoanTestContext.GrantDate), Ct);

        var posted = await _context.Resend.HandleAsync(Ct);

        Assert.Equal(1, posted);
        Assert.Equal(2, _context.Ledger.Calls.Count);
        Assert.Equal(_context.Ledger.Calls[0].Key, _context.Ledger.Calls[1].Key);
        Assert.Equivalent(_context.Ledger.Calls[0].Request, _context.Ledger.Calls[1].Request, strict: true);
        var contract = Assert.Single(_context.Contracts.Contracts);
        Assert.Equal(view.Id, contract.Id);
        Assert.Equal(LoanStatus.Active, contract.Status);
        Assert.Equal(LoanTestContext.GrantDate, contract.GrantDate);
    }

    [Fact]
    public async Task Resend_ClosedPeriod_RedatesToTodayWithNewKey()
    {
        var contract = _context.AddPendingPayment(PaymentDate);
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("entry.booking_date_in_closed_period"));

        var posted = await _context.Resend.HandleAsync(Ct);

        Assert.Equal(1, posted);
        Assert.Equal(
            [$"loan-payment:{contract.Id}:1:2026-03-25", $"loan-payment:{contract.Id}:1:2026-04-20"],
            _context.Ledger.Calls.Select(c => c.Key));
        Assert.Equal(LoanTestContext.Today, _context.Ledger.Calls[1].Request.BookingDate);
        Assert.Equal(LoanTestContext.Today, contract.Installments[0].PaidOn);

        // The new date is saved before it is used. Otherwise, after a lost response, the next day's cycle would start
        // from the old date again, redate to another day and post twice.
        Assert.Equal(1, _context.Ledger.Calls[1].SavesBefore);
    }

    [Fact]
    public async Task Resend_ClosedPeriod_RedatesGrant()
    {
        var contract = _context.AddPendingGrant();
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("entry.booking_date_in_closed_period"));

        await _context.Resend.HandleAsync(Ct);

        Assert.Equal(LoanTestContext.Today, contract.GrantDate);
        Assert.Equal(LoanTestContext.GrantDate, contract.RequestedGrantDate);
    }

    [Fact]
    public async Task Resend_RedatedAndStillUnavailable_KeepsNewDate()
    {
        var contract = _context.AddPendingPayment(PaymentDate);
        _context.Ledger.FailNextWith(
            LoanTestContext.Rejected("entry.booking_date_in_closed_period"), new TimeoutException());

        Assert.Equal(0, await _context.Resend.HandleAsync(Ct));

        Assert.Equal(InstallmentStatus.PendingPosting, contract.Installments[0].Status);
        Assert.Equal(LoanTestContext.Today, contract.Installments[0].PaymentPostingDate);
    }

    [Fact]
    public async Task Resend_BusinessError_CancelsPayment()
    {
        var contract = _context.AddPendingPayment(PaymentDate);
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("account.insufficient_balance"));

        Assert.Equal(0, await _context.Resend.HandleAsync(Ct));

        Assert.Equal(InstallmentStatus.Open, contract.Installments[0].Status);
        Assert.Equal(1, _context.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Resend_BusinessError_RejectsGrant()
    {
        var contract = _context.AddPendingGrant();
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("account.closed"));

        Assert.Equal(0, await _context.Resend.HandleAsync(Ct));

        Assert.Equal(LoanStatus.Rejected, contract.Status);
        Assert.Equal("account.closed", contract.RejectionCode);
    }

    [Fact]
    public async Task Resend_StillUnavailable_KeepsPending()
    {
        var contract = _context.AddPendingPayment(PaymentDate);
        _context.Ledger.FailNextWith(new TimeoutException());

        Assert.Equal(0, await _context.Resend.HandleAsync(Ct));

        Assert.Equal(InstallmentStatus.PendingPosting, contract.Installments[0].Status);
        Assert.Equal(PaymentDate, contract.Installments[0].PaymentPostingDate);
    }

    [Fact]
    public async Task Resend_OneFails_OthersAreStillPosted()
    {
        var first = _context.AddPendingGrant("key-1");
        var second = _context.AddPendingGrant("key-2");
        _context.Ledger.FailNextWith(new TimeoutException());

        Assert.Equal(1, await _context.Resend.HandleAsync(Ct));

        Assert.Equal(LoanStatus.PendingGrant, first.Status);
        Assert.Equal(LoanStatus.Active, second.Status);
    }
}
