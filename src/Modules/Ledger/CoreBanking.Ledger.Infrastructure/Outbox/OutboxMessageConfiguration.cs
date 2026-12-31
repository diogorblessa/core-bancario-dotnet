using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Outbox;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");

        builder.HasKey(m => m.Id).IsClustered(false);
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.Property(m => m.Type).HasMaxLength(200).IsUnicode(false);

        // JSON, nvarchar(max) by default.
        builder.Property(m => m.Payload);

        builder.Property(m => m.Sequence).UseIdentityColumn();
        builder.Property(m => m.LastError).HasMaxLength(OutboxMessage.MaxLastErrorLength);
        builder.Property(m => m.TraceParent).HasMaxLength(OutboxMessage.TraceParentLength).IsUnicode(false);

        // Only pending messages are indexed, so the publisher's scan stays small however large the table grows.
        builder.HasIndex(m => m.Sequence)
            .HasFilter("[ProcessedAt] IS NULL")
            .HasDatabaseName("IX_OutboxMessages_Pending");
    }
}
