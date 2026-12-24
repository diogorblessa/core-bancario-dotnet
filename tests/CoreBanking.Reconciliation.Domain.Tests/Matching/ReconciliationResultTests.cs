using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Domain.Tests.Matching;

// Difference is statement - ledger, and a missing side counts as zero.
public class ReconciliationResultTests
{
    private static readonly DateOnly Date = new(2026, 11, 20);

    [Fact]
    public void Difference_AmountMismatch_IsStatementMinusLedger()
    {
        var result = new ReconciliationResult(Date, "DEP-1", ReconciliationStatus.AmountMismatch, Guid.NewGuid(), 200m, 201m);

        Assert.Equal(1.00m, result.Difference);
    }

    [Fact]
    public void Difference_MissingInStatement_IsMinusLedger()
    {
        var result = new ReconciliationResult(Date, "DEP-1", ReconciliationStatus.MissingInStatement, Guid.NewGuid(), 3400m, null);

        Assert.Equal(-3400.00m, result.Difference);
    }

    [Fact]
    public void Difference_MissingInLedger_IsStatement()
    {
        var result = new ReconciliationResult(Date, "BOL-1", ReconciliationStatus.MissingInLedger, null, null, 1250m);

        Assert.Equal(1250.00m, result.Difference);
    }

    [Fact]
    public void Difference_Matched_IsZero()
    {
        var result = new ReconciliationResult(Date, "DEP-1", ReconciliationStatus.Matched, Guid.NewGuid(), 100m, 100m);

        Assert.Equal(0m, result.Difference);
    }
}
