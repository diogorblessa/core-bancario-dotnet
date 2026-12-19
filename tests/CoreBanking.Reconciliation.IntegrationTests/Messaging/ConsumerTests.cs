using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Infrastructure;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

    // Automatic recovery is off, so a connection the broker closes (a restart, for example) must end the subscription
    // like a deleted queue does, and the consumer connects again.
    [Fact]
    public async Task ConnectionClosedByBroker_ConsumerComesBack()
    {
        var ct = TestContext.Current.CancellationToken;
        var posted = Deposit(35m);
        using var consumer = new JournalEntryPostedConsumer(
            fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
        await consumer.StartAsync(ct);
        try
        {
            await using (var before = await fixture.ConnectToRabbitMqAsync(ct))
            {
                await WaitForConsumerAsync(before, ct);
            }

            await fixture.CloseRabbitMqConnectionsAsync(ct);

            await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
            await WaitForConsumerAsync(connection, ct);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
            await PublishAsync(channel, Guid.NewGuid(), posted, retryCount: null, ct);
            await WaitForLedgerItemAsync(posted.JournalEntryId, ct);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    // The inbox row is saved first, then the ledger item. If saving the item fails, the rollback also removes the inbox
    // row, so the next delivery processes the message instead of skipping it as a duplicate.
    [Fact]
    public async Task SaveFailsAfterInboxRow_NothingIsKeptAndRetryProcessesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = Guid.NewGuid();
        var posted = Deposit(40m);

        await using (var failing = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(fixture.Configuration)
            .AddReconciliationModule(fixture.Configuration)
            .ConfigureDbContext<ReconciliationDbContext>(o => o.AddInterceptors(new FailingLedgerItemSave()))
            .BuildServiceProvider(validateScopes: true))
        await using (var scope = failing.CreateAsyncScope())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>().ProcessAsync(messageId, posted, ct));
        }

        Assert.Equal(0, await CountProcessedAsync(messageId, ct));
        Assert.Equal(0, await CountLedgerItemsAsync(posted.JournalEntryId, ct));

        await ProcessAsync(messageId, posted, ct);

        Assert.Equal(1, await CountProcessedAsync(messageId, ct));
        Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
    }

    // Moving a message from the DLQ back to the main queue after it was processed (by hand, or because the first
    // attempt committed and only the ack was lost) must not create a second item. The inbox skips it and acks it.
    [Fact]
    public async Task ProcessedMessageRepublishedFromDlq_IsSkipped()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = Guid.NewGuid();
        var posted = Deposit(60m);
        var sentinel = Deposit(1m);
        await ProcessAsync(messageId, posted, ct);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await ReconciliationTopology.DeclareAsync(channel, ct);

        // The copy as the DLQ holds it: the last attempt's count. A new message after it shows the copy was handled,
        // since the consumer handles deliveries one at a time and in order.
        await PublishAsync(channel, messageId, posted, retryCount: ReconciliationTopology.MaxAttempts - 1, ct);
        await PublishAsync(channel, Guid.NewGuid(), sentinel, retryCount: null, ct);
        using var consumer = new JournalEntryPostedConsumer(
            fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
        await consumer.StartAsync(ct);
        try
        {
            await WaitForLedgerItemAsync(sentinel.JournalEntryId, ct);
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }

        Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
        Assert.Equal(1, await CountProcessedAsync(messageId, ct));
        Assert.DoesNotContain(messageId.ToString(), await MessageIdsInAsync(ReconciliationTopology.DeadLetterQueue, ct));
        Assert.DoesNotContain(messageId.ToString(), await MessageIdsInAsync(ReconciliationTopology.RetryQueue, ct));
    }

    // The service stops while a message is in the middle of its transaction (here it waits on the date's lock, held by
    // another transaction). Nothing is committed and nothing is acked, so the broker delivers the message again to the
    // next consumer, which creates the item once.
    [Fact]
    public async Task StoppedMidMessage_MessageIsRedeliveredAndProcessedOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var date = new DateOnly(2026, 5, 10);
        var messageId = Guid.NewGuid();
        var posted = Deposit(80m, date);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await ReconciliationTopology.DeclareAsync(channel, ct);

        await using (var holder = fixture.Scopes.CreateAsyncScope())
        {
            var db = holder.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await holder.ServiceProvider.GetRequiredService<IReconciliationLock>().AcquireAsync(date, ct);

            await PublishAsync(channel, messageId, posted, retryCount: null, ct);
            using var stopped = new JournalEntryPostedConsumer(
                fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
            await stopped.StartAsync(ct);

            // The inbox row is written before the lock, so it shows the message is inside its transaction. It is not
            // committed, so it is read without waiting.
            await WaitUntilAsync(async () => await CountUncommittedProcessedAsync(messageId, ct) == 1, ct);
            await stopped.StopAsync(CancellationToken.None);
        }

        Assert.Equal(0, await CountProcessedAsync(messageId, ct));
        using var restarted = new JournalEntryPostedConsumer(
            fixture.Scopes, fixture.Configuration, NullLogger<JournalEntryPostedConsumer>.Instance);
        await restarted.StartAsync(ct);
        try
        {
            await WaitForLedgerItemAsync(posted.JournalEntryId, ct);
        }
        finally
        {
            await restarted.StopAsync(CancellationToken.None);
        }

        Assert.Equal(1, await CountLedgerItemsAsync(posted.JournalEntryId, ct));
        Assert.Equal(1, await CountProcessedAsync(messageId, ct));
    }

    private static async Task PublishAsync(
        IChannel channel, Guid messageId, JournalEntryPosted posted, int? retryCount, CancellationToken ct) =>
        await channel.BasicPublishAsync(
            LedgerEvents.Exchange,
            LedgerEvents.JournalEntryPostedRoutingKey,
            mandatory: true,
            new BasicProperties
            {
                MessageId = messageId.ToString(),
                Type = JournalEntryPosted.EventType,
                Headers = retryCount is { } count
                    ? new Dictionary<string, object?> { [ReconciliationTopology.RetryCountHeader] = count }
                    : null,
            },
            JsonSerializer.SerializeToUtf8Bytes(posted, JsonSerializerOptions.Web),
            ct);

    private async Task WaitForLedgerItemAsync(Guid journalEntryId, CancellationToken ct) =>
        await WaitUntilAsync(async () => await CountLedgerItemsAsync(journalEntryId, ct) == 1, ct);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The condition was not met in 15 seconds.");
            await Task.Delay(200, ct);
        }
    }

    // Reads without taking messages: each one goes back to the queue when the channel closes.
    private async Task<List<string?>> MessageIdsInAsync(string queue, CancellationToken ct)
    {
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var ids = new List<string?>();
        while (await channel.BasicGetAsync(queue, autoAck: false, ct) is { } message)
        {
            ids.Add(message.BasicProperties.MessageId);
        }

        return ids;
    }

    private async Task<int> CountUncommittedProcessedAsync(Guid messageId, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        return await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM reconciliation.ProcessedMessages WITH (NOLOCK) WHERE MessageId = {messageId}")
            .SingleAsync(ct);
    }

    // Fails the save that writes the ledger item, the one after the inbox row.
    private sealed class FailingLedgerItemSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<LedgerItem>().Any(e => e.State == EntityState.Added)
                ? throw new InvalidOperationException("Simulated failure after the inbox row.")
                : base.SavingChangesAsync(eventData, result, cancellationToken);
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

    private static JournalEntryPosted Deposit(decimal amount, DateOnly? date = null) =>
        new(
            Guid.NewGuid(),
            date ?? new DateOnly(2026, 12, 18),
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
