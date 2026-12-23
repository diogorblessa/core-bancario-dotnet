namespace CoreBanking.Ledger.Contracts.Postings;

// Amount is always positive, in BRL, with at most 2 decimal places.
public sealed record LedgerPostingLine(string AccountCode, LedgerPostingSide Side, decimal Amount);
