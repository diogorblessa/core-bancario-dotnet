using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Reconciliation.Infrastructure.Inbox;

internal sealed class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
{
    public const string PrimaryKey = "PK_ProcessedMessages";

    public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
    {
        builder.ToTable("ProcessedMessages");

        // Non-clustered, like every Guid key in the ledger: random Guids would split the pages of a clustered index.
        builder.HasKey(m => m.MessageId).IsClustered(false).HasName(PrimaryKey);

        // The cleanup deletes by age, so it seeks this index instead of scanning the table.
        builder.HasIndex(m => m.ProcessedAt).HasDatabaseName("IX_ProcessedMessages_ProcessedAt");
    }
}
