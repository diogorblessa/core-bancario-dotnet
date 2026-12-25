using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

// TotalItems counts every line up to the date asked for, not only the ones on the page.
public sealed record AccountStatementView(int TotalItems, IReadOnlyList<AccountStatementLine> Items);
