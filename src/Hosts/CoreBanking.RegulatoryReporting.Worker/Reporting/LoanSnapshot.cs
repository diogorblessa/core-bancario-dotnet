namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// A contract as GET /loans returns it on the reference date. Same shape as the credit module's LoanPositionView,
// copied here because the worker references no module: it knows the API only through HTTP.
public sealed record LoanSnapshot(
    Guid ContractId,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    decimal Principal,
    DateOnly GrantDate,
    decimal Outstanding,
    decimal DueUpTo90Days,
    decimal DueOver90Days,
    decimal Overdue);
