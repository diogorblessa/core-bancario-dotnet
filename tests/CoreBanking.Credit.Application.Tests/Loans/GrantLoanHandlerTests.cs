using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Credit.Application.Tests.Loans;

public sealed class GrantLoanHandlerTests
{
    private readonly LoanTestContext _context = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Grant_PostsToLedgerAndActivates()
    {
        var view = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(LoanTestContext.GrantDate), Ct);

        var call = Assert.Single(_context.Ledger.Calls);
        Assert.Equal($"loan-grant:{view.Id}:2026-03-10", call.Key);
        Assert.Equal(LoanTestContext.GrantDate, call.Request.BookingDate);
        Assert.Equal($"loan-{view.Id}", call.Request.ExternalReference);
        Assert.Equal(
            [
                new LedgerPostingLine("1.6.1", LedgerPostingSide.Debit, 300.30m),
                new LedgerPostingLine("4.1.1.000001", LedgerPostingSide.Credit, 300.30m),
            ],
            call.Request.Lines);

        Assert.Equal(LoanStatus.Active, view.Status);
        Assert.Equal(LoanTestContext.GrantDate, view.GrantDate);
        Assert.Equal([1, 2], view.Installments.Select(i => i.Number));
        Assert.Equal(2, _context.UnitOfWork.SaveChangesCalls);
    }

    // If the process stops during the ledger call, the resender must find the contract.
    [Fact]
    public async Task Grant_IsSavedBeforeCallingLedger()
    {
        await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        Assert.Equal(1, Assert.Single(_context.Ledger.Calls).SavesBefore);
    }

    [Fact]
    public async Task Grant_WithoutDate_UsesTodayInSaoPaulo()
    {
        var view = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        Assert.Equal(LoanTestContext.Today, view.GrantDate);
    }

    [Fact]
    public async Task Grant_LedgerRejects_RejectsContractAndThrows()
    {
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("entry.booking_date_in_closed_period"));

        var error = await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct));

        Assert.Equal("entry.booking_date_in_closed_period", error.Code);
        var contract = Assert.Single(_context.Contracts.Contracts);
        Assert.Equal(LoanStatus.Rejected, contract.Status);
        Assert.Equal("entry.booking_date_in_closed_period", contract.RejectionCode);
        Assert.Equal(2, _context.UnitOfWork.SaveChangesCalls);
    }

    // Refused before anything is saved. Saved as pending, a technical failure on the first ledger call would let the
    // resender redate it to today and grant it anyway.
    [Fact]
    public async Task Grant_DateInClosedPeriod_ThrowsWithoutSavingOrPosting()
    {
        _context.Periods.ClosedThrough = new DateOnly(2026, 3, 31);

        var error = await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Grant.HandleAsync(LoanTestContext.GrantCommand(LoanTestContext.GrantDate), Ct));

        Assert.Equal("entry.booking_date_in_closed_period", error.Code);
        Assert.Empty(_context.Contracts.Contracts);
        Assert.Empty(_context.Ledger.Calls);
        Assert.Equal(0, _context.UnitOfWork.SaveChangesCalls);
    }

    // The domain's own errors come first, as when only the ledger checked the period.
    [Fact]
    public async Task Grant_DateInClosedPeriodAndScheduleMismatch_ThrowsScheduleMismatch()
    {
        _context.Periods.ClosedThrough = new DateOnly(2026, 3, 31);
        var command = LoanTestContext.GrantCommand(LoanTestContext.GrantDate) with { Principal = 999.99m };

        var error = await Assert.ThrowsAsync<CreditException>(() => _context.Grant.HandleAsync(command, Ct));

        Assert.Equal("loan.schedule_mismatch", error.Code);
    }

    // The same request gets the same answer, even if the first one never reached the client.
    [Fact]
    public async Task Grant_SameKeyAfterRejection_ThrowsSameCodeWithoutPosting()
    {
        _context.Ledger.FailNextWith(LoanTestContext.Rejected("account.closed"));
        await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct));

        var error = await Assert.ThrowsAsync<LedgerRejectedException>(
            () => _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct));

        Assert.Equal("account.closed", error.Code);
        Assert.Single(_context.Ledger.Calls);
        Assert.Single(_context.Contracts.Contracts);
    }

    [Fact]
    public async Task Grant_LedgerUnavailable_LeavesPending()
    {
        _context.Ledger.FailNextWith(new TimeoutException());

        var view = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        Assert.Equal(LoanStatus.PendingGrant, view.Status);
        Assert.Null(view.GrantDate);
    }

    [Fact]
    public async Task Grant_SameKeySameHash_ReturnsExistingWithoutPosting()
    {
        var first = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        var second = await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        Assert.Equal(first.Id, second.Id);
        Assert.Single(_context.Ledger.Calls);
        Assert.Single(_context.Contracts.Contracts);
    }

    [Fact]
    public async Task Grant_SameKeyDifferentHash_Throws()
    {
        await _context.Grant.HandleAsync(LoanTestContext.GrantCommand(), Ct);

        var error = await Assert.ThrowsAsync<CreditException>(
            () => _context.Grant.HandleAsync(LoanTestContext.GrantCommand(hash: "hash-2"), Ct));

        Assert.Equal("idempotency.key_reuse_mismatch", error.Code);
        Assert.Single(_context.Ledger.Calls);
    }

    [Fact]
    public async Task Grant_UnknownCustomer_Throws()
    {
        var command = LoanTestContext.GrantCommand() with { CustomerId = Guid.NewGuid() };

        var error = await Assert.ThrowsAsync<NotFoundException>(() => _context.Grant.HandleAsync(command, Ct));

        Assert.Equal("Customer", error.Resource);
        Assert.Empty(_context.Contracts.Contracts);
    }
}
