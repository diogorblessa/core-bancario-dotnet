using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using RabbitMQ.Client;

namespace CoreBanking.Reconciliation.IntegrationTests.Messaging;

// Every test uses new message and journal entry ids, so rows left by other tests never get in the way.
[Collection(ReconciliationCollection.Name)]
public sealed class ConsumerTests(ReconciliationFixture fixture)
{
    [Fact]
    public async Task SameMessageTwice_CreatesOneLedgerItem()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = Guid.NewGuid();
        var posted = Deposit(100m);

        await ProcessAsync(messageId, posted, ct);
        await ProcessAsync(messageId, posted, ct);

        Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
        Assert.Equal(1, await CountProcessedAsync(messageId, ct));
    }

    [Fact]
    public async Task ConcurrentCopies_CreateOneLedgerItem()
    {
        var ct = TestContext.Current.CancellationToken;

        // A race does not happen on every run, so the test repeats it.
        for (var i = 0; i < 10; i++)
        {
            var messageId = Guid.NewGuid();
            var posted = Deposit(100m);

            await Task.WhenAll(ProcessAsync(messageId, posted, ct), ProcessAsync(messageId, posted, ct));

            Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
            Assert.Equal(1, await CountProcessedAsync(messageId, ct));
        }
    }

    [Fact]
    public async Task TransferEvent_IsIgnoredAndRecorded()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = Guid.NewGuid();
        var posted = new JournalEntryPosted(
            Guid.NewGuid(),
            new DateOnly(2026, 12, 18),
            DateTimeOffset.UtcNow,
            "TRF-1",
            ReversalOf: null,
            [
                new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Debit", 25m),
                new PostedLine(Guid.NewGuid(), "4.1.1.000002", "Credit", 25m),
            ]);

        await ProcessAsync(messageId, posted, ct);

        Assert.Equal(0, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
        Assert.Equal(1, await CountProcessedAsync(messageId, ct));
    }

    [Fact]
    public async Task PublishedEvent_IsConsumed()
    {
        var ct = TestContext.Current.CancellationToken;
        var posted = Deposit(250m);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        // Declared first, so the message waits in the queue until the consumer starts, as after a restart.
        await ReconciliationTopology.DeclareAsync(channel, ct);
        await channel.BasicPublishAsync(
            LedgerEvents.Exchange,
            LedgerEvents.JournalEntryPostedRoutingKey,
            mandatory: true,
            new BasicProperties
            {
                MessageId = Guid.NewGuid().ToString(),
                Type = JournalEntryPosted.EventType,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
            },
            JsonSerializer.SerializeToUtf8Bytes(posted, JsonSerializerOptions.Web),
            ct);

        using var consumer = new JournalEntryPostedConsumer(
            fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
        await consumer.StartAsync(ct);
        try
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
            while (await CountLedgerItemsAsync(posted.JournalEntryId, ct) == 0 && DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(200, ct);
            }

            Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    private static JournalEntryPosted Deposit(decimal amount) =>
        new(
            Guid.NewGuid(),
            new DateOnly(2026, 12, 18),
            DateTimeOffset.UtcNow,
            $"DEP-{Guid.NewGuid():N}",
            ReversalOf: null,
            [
                new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", amount),
                new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", amount),
            ]);

    // Each call gets its own scope and DbContext, like each delivery in the consumer.
    private async Task ProcessAsync(Guid messageId, JournalEntryPosted posted, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>().ProcessAsync(messageId, posted, ct);
    }

    private async Task<int> CountLedgerItemsAsync(Guid journalEntryId, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        return await db.LedgerItems.CountAsync(i => i.JournalEntryId == journalEntryId, ct);
    }

    private async Task<int> CountProcessedAsync(Guid messageId, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        return await db.ProcessedMessages.CountAsync(m => m.MessageId == messageId, ct);
    }
}
