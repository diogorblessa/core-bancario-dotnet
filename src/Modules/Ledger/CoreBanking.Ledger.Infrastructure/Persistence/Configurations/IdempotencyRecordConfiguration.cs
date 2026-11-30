using CoreBanking.Ledger.Application.Idempotency;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public const string PrimaryKey = "PK_IdempotencyRecords";

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");

        // The key itself is the primary key: one row per key, enforced by the database.
        builder.HasKey(r => r.Key).IsClustered(false).HasName(PrimaryKey);
        builder.Property(r => r.Key).HasMaxLength(IdempotencyRecord.MaxKeyLength);

        // SHA-256 in hexadecimal.
        builder.Property(r => r.RequestHash).HasMaxLength(64).IsUnicode(false);
    }
}
