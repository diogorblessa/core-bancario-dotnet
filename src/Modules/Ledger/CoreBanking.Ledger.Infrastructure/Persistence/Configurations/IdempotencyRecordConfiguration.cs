using CoreBanking.Ledger.Application.Idempotency;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public const string PrimaryKey = "PK_IdempotencyRecords";

    public const string KeyCollation = "Latin1_General_100_BIN2";

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");

        // The key itself is the primary key: one row per key, enforced by the database.
        builder.HasKey(r => r.Key).IsClustered(false).HasName(PrimaryKey);
        // Binary collation: the key is compared byte for byte, like the sp_getapplock lock taken on it.
        // With the database's case-insensitive collation, "Key-A" would find the record saved for "key-a".
        builder.Property(r => r.Key).HasMaxLength(IdempotencyRecord.MaxKeyLength).UseCollation(KeyCollation);

        // SHA-256 in hexadecimal.
        builder.Property(r => r.RequestHash).HasMaxLength(64).IsUnicode(false);

        // The cleanup deletes by age, so it seeks this index instead of scanning the table.
        builder.HasIndex(r => r.CreatedAt).HasDatabaseName("IX_IdempotencyRecords_CreatedAt");
    }
}
