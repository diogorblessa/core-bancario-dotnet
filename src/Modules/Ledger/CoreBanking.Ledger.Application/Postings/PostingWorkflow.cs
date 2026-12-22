using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Entries;

using Microsoft.Extensions.Logging;

namespace CoreBanking.Ledger.Application.Postings;

public sealed partial class PostingWorkflow(
    IAccountRepository accounts,
    IJournalEntryRepository entries,
    IAccountingCalendarRepository calendars,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<PostingWorkflow> logger)
{
    public async Task<PostingResult> PostAsync(JournalEntry entry, CancellationToken ct)
    {
        var accountsById = (await accounts.GetByIdsAsync(entry.AccountIds, ct)).ToDictionary(a => a.Id);

        foreach (var accountId in entry.AccountIds)
        {
            if (!accountsById.ContainsKey(accountId))
            {
                throw new NotFoundException("Account", accountId);
            }
        }

        var calendar = await calendars.GetAsync(ct);
        calendar.EnsureCanBook(entry.BookingDate, LedgerClock.Today(time));

        foreach (var posting in entry.Postings)
        {
            accountsById[posting.AccountId].Apply(posting.Side, posting.Amount);
        }

        entries.Add(entry);
        await unitOfWork.SaveChangesAsync(ct);
        LogEntrySaved(logger, entry.Id, entry.BookingDate, entry.ExternalReference, entry.ReversalOf);

        return new PostingResult(entry.Id);
    }

    // Saved, not yet committed: the caller's transaction may still roll it back (see IdempotentExecutor's logs).
    [LoggerMessage(Level = LogLevel.Information,
        Message = "Journal entry {JournalEntryId} saved for {BookingDate} (reference {ExternalReference}, reversal of {ReversalOf})")]
    private static partial void LogEntrySaved(
        ILogger logger, Guid journalEntryId, DateOnly bookingDate, string? externalReference, Guid? reversalOf);
}
