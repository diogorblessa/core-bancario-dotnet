using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence;

// SaveChanges runs in one database transaction: either every change is saved or none is.
internal sealed class EfUnitOfWork(LedgerDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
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

    // 2601: duplicate key in a unique index. 2627: duplicate key in a unique constraint or primary key.
    // The message names the index, for example "... with unique index 'UX_Customers_Document'".
    private static bool IsUniqueViolation(DbUpdateException ex, string indexName) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql
        && sql.Message.Contains($"'{indexName}'", StringComparison.Ordinal);
}
