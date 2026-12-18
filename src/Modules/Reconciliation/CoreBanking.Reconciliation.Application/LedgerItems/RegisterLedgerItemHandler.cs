using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.LedgerItems;

namespace CoreBanking.Reconciliation.Application.LedgerItems;

// Turns a posted journal entry into the ledger item the statement is matched against. Does not save:
// the caller saves the item together with the inbox record, in one transaction.
public sealed class RegisterLedgerItemHandler(ILedgerItemRepository items)
{
    public LedgerItem? Handle(JournalEntryPosted posted)
    {
        // Signed from the bank's point of view: a debit to the settlement account is money in.
        var amount = posted.Lines
            .Where(l => l.AccountCode == LedgerEvents.SettlementAccountCode)
            .Sum(l => l.Side == "Debit" ? l.Amount : -l.Amount);

        // No settlement line (a transfer between customers) never shows up in the statement.
        if (amount == 0m)
        {
            return null;
        }

        var item = LedgerItem.Create(
            posted.JournalEntryId,
            posted.ExternalReference,
            posted.BookingDate,
            posted.RecordedAt,
            amount);
        items.Add(item);
        return item;
    }
}
