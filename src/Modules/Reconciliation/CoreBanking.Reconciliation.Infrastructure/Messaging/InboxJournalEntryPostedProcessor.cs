using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Application.LedgerItems;
using CoreBanking.Reconciliation.Infrastructure.Inbox;
using CoreBanking.Reconciliation.Infrastructure.Persistence;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// Records the message in the inbox and applies its effect in one transaction, so a copy delivered again is a no-op.
// The primary key is the only check: a SELECT first would let two concurrent copies both see "not processed".
internal sealed partial class InboxJournalEntryPostedProcessor(
    ReconciliationDbContext db,
    RegisterLedgerItemHandler handler,
    TimeProvider time,
    ILogger<InboxJournalEntryPostedProcessor> logger)
    : IJournalEntryPostedProcessor
{
    public async Task ProcessAsync(Guid messageId, JournalEntryPosted posted, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The inbox row is inserted first, on its own. A second copy then waits on this key until the first commits,
        // and fails on PK_ProcessedMessages, never on the ledger item's key.
        db.ProcessedMessages.Add(new ProcessedMessage(messageId, time.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex))
        {
            // Disposing the transaction without a commit rolls it back.
            LogDuplicate(logger, messageId);
            return;
        }

        handler.Handle(posted);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // 2627: duplicate key in a primary key. The message names it, for example "... constraint 'PK_ProcessedMessages'".
    private static bool IsDuplicate(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2627 } sql
        && sql.Message.Contains($"'{ProcessedMessageConfiguration.PrimaryKey}'", StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} was already processed, skipping")]
    private static partial void LogDuplicate(ILogger logger, Guid messageId);
}
