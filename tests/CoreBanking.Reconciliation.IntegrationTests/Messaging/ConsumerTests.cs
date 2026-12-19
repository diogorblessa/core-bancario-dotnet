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

    // The broker cancels the subscription when the queue is deleted, for example to recreate it as a quorum queue.
    // The consumer must notice, connect again and declare the queue, or it stops consuming in silence.
    [Fact]
    public async Task QueueDeletedWhileConsuming_ConsumerComesBack()
    {
        var ct = TestContext.Current.CancellationToken;
        var posted = Deposit(75m);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        using var consumer = new JournalEntryPostedConsumer(
            fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
        await consumer.StartAsync(ct);
        try
        {
            await WaitForConsumerAsync(connection, ct);
            await using (var channel = await connection.CreateChannelAsync(cancellationToken: ct))
            {
                await channel.QueueDeleteAsync(ReconciliationTopology.Queue, cancellationToken: ct);
            }

            await WaitForConsumerAsync(connection, ct);
            await using (var channel = await connection.CreateChannelAsync(cancellationToken: ct))
            {
                await channel.BasicPublishAsync(
                    LedgerEvents.Exchange,
                    LedgerEvents.JournalEntryPostedRoutingKey,
                    mandatory: true,
                    new BasicProperties { MessageId = Guid.NewGuid().ToString(), Type = JournalEntryPosted.EventType },
                    JsonSerializer.SerializeToUtf8Bytes(posted, JsonSerializerOptions.Web),
                    ct);
            }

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

    // A passive declare of a missing queue closes its channel, so each attempt opens a new one.
    private static async Task WaitForConsumerAsync(IConnection connection, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
        while (true)
        {
            try
            {
                await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
                if ((await channel.QueueDeclarePassiveAsync(ReconciliationTopology.Queue, ct)).ConsumerCount > 0)
                {
                    return;
                }
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, "The consumer did not subscribe to the queue in 20 seconds.");
            await Task.Delay(200, ct);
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
