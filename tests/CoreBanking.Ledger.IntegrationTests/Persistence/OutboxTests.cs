using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class OutboxTests(SqlServerFixture fixture)
{
    private static readonly DateOnly Today = LedgerClock.Today(TimeProvider.System);

    [Fact]
    public async Task SaveEntry_WritesOutboxMessageInSameTransaction()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;
        Guid entryId;

        await using (var scope = fixture.CreateScope())
        {
            accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
            entryId = (await scope.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
        }

        await using var reader = fixture.CreateScope();
        var entry = await reader.Entries.GetByIdAsync(entryId, ct);
        var account = await reader.Accounts.GetByIdAsync(accountId, ct);
        var message = Assert.Single(await OutboxMessagesForAsync(reader, entryId, ct));
        var posted = JsonSerializer.Deserialize<JournalEntryPosted>(message.Payload, JsonSerializerOptions.Web);

        Assert.Equal(JournalEntryPosted.EventType, message.Type);
        Assert.Equal(entry!.RecordedAt, message.OccurredAt);
        Assert.Null(message.ProcessedAt);
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.LastError);
        Assert.NotNull(posted);
        Assert.Equal(entryId, posted.JournalEntryId);
        Assert.Equal(Today, posted.BookingDate);
        Assert.Equal("EXT-TEST", posted.ExternalReference);
        Assert.Null(posted.ReversalOf);
        Assert.Equal(2, posted.Lines.Count);
        Assert.Contains(posted.Lines, l => l.AccountId == accountId && l.AccountCode == account!.Code && l.Side == "Credit" && l.Amount == 100m);
        Assert.Contains(posted.Lines, l => l.AccountCode == ChartOfAccounts.SettlementAccount && l.Side == "Debit" && l.Amount == 100m);
    }

    // The relay publishes in Sequence order. The database assigns it, so it does not depend on the application clock.
    [Fact]
    public async Task SaveEntries_GetIncreasingSequence()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid firstId;
        Guid secondId;

        await using (var scope = fixture.CreateScope())
        {
            var accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
            firstId = (await scope.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
            secondId = (await scope.DepositAsync(accountId, 50m, Today, ct)).JournalEntryId;
        }

        await using var reader = fixture.CreateScope();
        var first = Assert.Single(await OutboxMessagesForAsync(reader, firstId, ct));
        var second = Assert.Single(await OutboxMessagesForAsync(reader, secondId, ct));

        Assert.True(second.Sequence > first.Sequence);
    }

    [Fact]
    public async Task FailedSave_WritesNoOutboxMessage()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid entryId;

        await using (var setup = fixture.CreateScope())
        {
            var accountId = (await setup.CreateCustomerAsync(ct)).AccountId;
            entryId = (await setup.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
        }

        // The second reversal is rejected by the database (unique index), so its event must be rolled back with it.
        await using var first = fixture.CreateScope();
        await using var second = fixture.CreateScope();
        var firstOriginal = await first.Entries.GetByIdAsync(entryId, ct);
        var secondOriginal = await second.Entries.GetByIdAsync(entryId, ct);
        var firstReversal = firstOriginal!.CreateReversal(Today, DateTimeOffset.UtcNow);
        var secondReversal = secondOriginal!.CreateReversal(Today, DateTimeOffset.UtcNow);
        first.Entries.Add(firstReversal);
        second.Entries.Add(secondReversal);

        await first.UnitOfWork.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<DomainException>(() => second.UnitOfWork.SaveChangesAsync(ct));

        await using var reader = fixture.CreateScope();
        Assert.Single(await OutboxMessagesForAsync(reader, firstReversal.Id, ct));
        Assert.Empty(await OutboxMessagesForAsync(reader, secondReversal.Id, ct));
    }

    [Fact]
    public async Task SaveReversal_EventCarriesOriginalAndInvertedSides()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;
        Guid entryId;
        Guid reversalId;

        await using (var scope = fixture.CreateScope())
        {
            accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
            entryId = (await scope.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
        }

        await using (var scope = fixture.CreateScope())
        {
            var original = await scope.Entries.GetByIdAsync(entryId, ct);
            var reversal = original!.CreateReversal(Today, DateTimeOffset.UtcNow);
            scope.Entries.Add(reversal);
            await scope.UnitOfWork.SaveChangesAsync(ct);
            reversalId = reversal.Id;
        }

        await using var reader = fixture.CreateScope();
        var message = Assert.Single(await OutboxMessagesForAsync(reader, reversalId, ct));
        var posted = JsonSerializer.Deserialize<JournalEntryPosted>(message.Payload, JsonSerializerOptions.Web);

        Assert.NotNull(posted);
        Assert.Equal(reversalId, posted.JournalEntryId);
        Assert.Equal(entryId, posted.ReversalOf);
        Assert.Equal("EXT-TEST", posted.ExternalReference);
        Assert.Equal(2, posted.Lines.Count);
        Assert.Contains(posted.Lines, l => l.AccountId == accountId && l.Side == "Debit" && l.Amount == 100m);
        Assert.Contains(posted.Lines, l => l.AccountCode == ChartOfAccounts.SettlementAccount && l.Side == "Credit" && l.Amount == 100m);
    }

    // The payload is JSON; the entry id appears in it as a lowercase GUID.
    private static Task<List<OutboxMessage>> OutboxMessagesForAsync(LedgerScope scope, Guid entryId, CancellationToken ct) =>
        scope.Db.OutboxMessages
            .Where(m => m.Payload.Contains(entryId.ToString()))
            .ToListAsync(ct);
}
