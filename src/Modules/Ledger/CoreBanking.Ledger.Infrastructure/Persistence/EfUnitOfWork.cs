using System.Diagnostics;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Entries;
using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence;

// SaveChanges runs in one database transaction: either every change is saved or none is.
internal sealed class EfUnitOfWork(LedgerDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        await AddOutboxMessagesAsync(ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, JournalEntryConfiguration.ReversalOfIndex))
        {
            throw new DomainException("entry.already_reversed", "Entry has already been reversed.");
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, CustomerConfiguration.DocumentIndex))
        {
            throw new DomainException("customer.document_already_registered", "Document is already registered.");
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex, IdempotencyRecordConfiguration.PrimaryKey))
        {
            // Another request saved the same key first. The retry re-reads the key and replays that response.
            throw new ConcurrencyConflictException(ex);
        }
    }

    // Each new entry gets its event in the same SaveChanges, so the entry and the event are committed or rolled back together.
    private async Task AddOutboxMessagesAsync(CancellationToken ct)
    {
        var newEntries = db.ChangeTracker.Entries<JournalEntry>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        if (newEntries.Count == 0)
        {
            return;
        }

        var accountIds = newEntries.SelectMany(e => e.AccountIds).Distinct().ToList();
        var accountCodes = await db.Accounts
            .Where(a => accountIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Code })
            .ToDictionaryAsync(a => a.Id, a => a.Code, ct);

        // Only the W3C format fits the column and can be read back by the relay.
        var traceParent = Activity.Current is { IdFormat: ActivityIdFormat.W3C } request ? request.Id : null;

        foreach (var entry in newEntries)
        {
            var lines = entry.Postings
                .Select(p => new PostedLine(p.AccountId, accountCodes[p.AccountId], p.Side.ToString(), p.Amount.Amount))
                .ToList();

            db.OutboxMessages.Add(OutboxMessage.From(
                new JournalEntryPosted(
                    entry.Id, entry.BookingDate, entry.RecordedAt, entry.ExternalReference, entry.ReversalOf, lines),
                traceParent));
        }
    }

    // 2601: duplicate key in a unique index. 2627: duplicate key in a unique constraint or primary key.
    // The message names the index, for example "... with unique index 'UX_Customers_Document'".
    private static bool IsUniqueViolation(DbUpdateException ex, string indexName) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql
        && sql.Message.Contains($"'{indexName}'", StringComparison.Ordinal);
}
