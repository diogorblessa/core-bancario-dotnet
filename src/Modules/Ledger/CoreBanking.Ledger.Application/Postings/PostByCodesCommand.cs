using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Ledger.Application.Postings;

public sealed record PostByCodesCommand(
    DateOnly BookingDate, string Description, string ExternalReference, IReadOnlyList<LedgerPostingLine> Lines);
