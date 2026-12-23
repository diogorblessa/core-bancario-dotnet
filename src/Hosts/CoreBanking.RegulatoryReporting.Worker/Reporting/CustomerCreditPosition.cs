namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// What one customer owed on the reference date: the sum of their live contracts, split by days until due.
public sealed record CustomerCreditPosition(
    Guid CustomerId,
    string Name,
    string Document,
    decimal Total,
    decimal DueUpTo90Days,
    decimal DueOver90Days,
    decimal Overdue,
    IReadOnlyList<LoanSnapshot> Contracts);
