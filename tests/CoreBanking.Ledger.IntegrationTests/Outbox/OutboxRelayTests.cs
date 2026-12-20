using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

using RabbitMQ.Client;

namespace CoreBanking.Ledger.IntegrationTests.Outbox;

// The relay publishes every pending message in the shared database. Each test first drains what other tests left,
// then reads only its own messages.
[Collection(SqlServerCollection.Name)]
public sealed class OutboxRelayTests(SqlServerFixture sqlServer, RabbitMqFixture rabbitMq)
{
    private static readonly DateOnly Today = LedgerClock.Today(TimeProvider.System);

    [Fact]
    public async Task PostedEntry_IsPublishedToExchange()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var entryId = (await DepositAsync(1, ct))[0];
        await DrainAsync(relay, ct);

        var outbox = await OutboxMessageForAsync(entryId, ct);
        var delivered = Assert.Single(await ReadAllAsync(channel, queue, ct), m => m.Properties.MessageId == outbox.Id.ToString());
        var posted = JsonSerializer.Deserialize<JournalEntryPosted>(delivered.Body, JsonSerializerOptions.Web);

        Assert.Equal(JournalEntryPosted.EventType, delivered.Properties.Type);
        Assert.Equal("application/json", delivered.Properties.ContentType);
        Assert.Equal(DeliveryModes.Persistent, delivered.Properties.DeliveryMode);
        Assert.NotNull(posted);
        Assert.Equal(entryId, posted.JournalEntryId);
    }

    [Fact]
    public async Task PublishedMessage_IsMarkedProcessed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);

        var entryId = (await DepositAsync(1, ct))[0];
        await DrainAsync(relay, ct);

        var outbox = await OutboxMessageForAsync(entryId, ct);
        Assert.NotNull(outbox.ProcessedAt);
        Assert.Equal(0, outbox.Attempts);
        Assert.Null(outbox.LastError);
    }

    [Fact]
    public async Task BrokerDown_MessagesStayPendingAndArePublishedLater()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        // Nothing listens on port 1, so the relay cannot connect.
        var entryId = (await DepositAsync(1, ct))[0];
        await using (var down = CreateRelay("amqp://x:y@localhost:1"))
        {
            Assert.Equal(0, await down.PublishPendingAsync(ct));
        }

        var pending = await OutboxMessageForAsync(entryId, ct);
        Assert.Null(pending.ProcessedAt);
        Assert.Equal(1, pending.Attempts);
        Assert.NotNull(pending.LastError);

        Assert.Equal(1, await relay.PublishPendingAsync(ct));
        Assert.NotNull((await OutboxMessageForAsync(entryId, ct)).ProcessedAt);
    }

    // mandatory: true. Without a queue for the routing key the broker returns the message instead of dropping it.
    [Fact]
    public async Task NoQueueBound_MessageStaysPending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);
        await channel.QueueDeleteAsync(queue, cancellationToken: ct);

        var entryId = (await DepositAsync(1, ct))[0];

        Assert.Equal(0, await relay.PublishPendingAsync(ct));
        var pending = await OutboxMessageForAsync(entryId, ct);
        Assert.Null(pending.ProcessedAt);
        Assert.Equal(1, pending.Attempts);
        Assert.NotNull(pending.LastError);
    }

    [Fact]
    public async Task Messages_ArePublishedInSequenceOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var entryIds = await DepositAsync(3, ct);
        await DrainAsync(relay, ct);

        var expected = new List<string?>();
        foreach (var entryId in entryIds)
        {
            expected.Add((await OutboxMessageForAsync(entryId, ct)).Id.ToString());
        }

        var delivered = (await ReadAllAsync(channel, queue, ct))
            .Select(m => m.Properties.MessageId)
            .Where(expected.Contains)
            .ToList();
        Assert.Equal(expected, delivered);
    }

    // The broker confirmed the message, but the relay stopped before saving ProcessedAt (here, the save fails). The
    // message stays pending and goes out again with the same MessageId: at-least-once. The consumer's inbox, keyed
    // by MessageId, is what keeps the second copy from being processed twice.
    [Fact]
    public async Task SaveFailsAfterPublish_SameMessageIdIsPublishedAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var entryId = (await DepositAsync(1, ct))[0];
        await using (var failingServices = await ServicesWithFailingSaveAsync(ct))
        await using (var crashing = CreateRelay(rabbitMq.ConnectionString, failingServices.GetRequiredService<IServiceScopeFactory>()))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => crashing.PublishPendingAsync(ct));
        }

        var outbox = await OutboxMessageForAsync(entryId, ct);
        Assert.Null(outbox.ProcessedAt);
        await DrainAsync(relay, ct);

        var deliveries = (await ReadAllAsync(channel, queue, ct)).Count(m => m.Properties.MessageId == outbox.Id.ToString());
        Assert.Equal(2, deliveries);
        Assert.NotNull((await OutboxMessageForAsync(entryId, ct)).ProcessedAt);
    }

    // A relay inside the in-memory API would publish, or record failures, while these tests run.
    [Fact]
    public void ApiUnderTest_RunsNoCoreBankingHostedService()
    {
        var hosted = sqlServer.ApiServices.GetServices<IHostedService>();

        Assert.DoesNotContain(hosted, s => s.GetType().Assembly.GetName().Name!.StartsWith("CoreBanking.", StringComparison.Ordinal));
    }

    private OutboxRelay CreateRelay(string rabbitMqConnectionString, IServiceScopeFactory? scopes = null) => new(
        scopes ?? sqlServer.Scopes,
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:RabbitMq"] = rabbitMqConnectionString })
            .Build(),
        TimeProvider.System,
        NullLogger<OutboxRelay>.Instance);

    private static async Task DrainAsync(OutboxRelay relay, CancellationToken ct)
    {
        while (await relay.PublishPendingAsync(ct) > 0)
        {
        }
    }

    // Server-named, exclusive queue bound like the reconciliation queue will be. It disappears with the connection.
    private static async Task<string> BindQueueAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(LedgerEvents.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        var queue = await channel.QueueDeclareAsync(cancellationToken: ct);
        await channel.QueueBindAsync(queue.QueueName, LedgerEvents.Exchange, LedgerEvents.JournalEntryPostedRoutingKey, cancellationToken: ct);
        return queue.QueueName;
    }

    private static async Task<List<(IReadOnlyBasicProperties Properties, string Body)>> ReadAllAsync(
        IChannel channel, string queue, CancellationToken ct)
    {
        var messages = new List<(IReadOnlyBasicProperties, string)>();
        while (await channel.BasicGetAsync(queue, autoAck: true, ct) is { } message)
        {
            messages.Add((message.BasicProperties, Encoding.UTF8.GetString(message.Body.Span)));
        }

        return messages;
    }

    // The ledger module on the same database, with every save failing. The relay publishes, then cannot record it.
    private async Task<ServiceProvider> ServicesWithFailingSaveAsync(CancellationToken ct)
    {
        await using var scope = sqlServer.CreateScope();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = scope.Db.Database.GetConnectionString(),
            })
            .Build();

        return new ServiceCollection()
            .AddLedgerModule(configuration)
            .ConfigureDbContext<LedgerDbContext>(options => options.AddInterceptors(new FailingSaveInterceptor()))
            .BuildServiceProvider(validateScopes: true);
    }

    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated crash after publishing.");
    }

    // Deposits into one new account, one after another, and returns the entry ids in that order.
    private async Task<List<Guid>> DepositAsync(int count, CancellationToken ct)
    {
        await using var scope = sqlServer.CreateScope();
        var accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
        var entryIds = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            entryIds.Add((await scope.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId);
        }

        return entryIds;
    }

    // A new scope each time, so the row is read from the database and not from a tracked entity.
    private async Task<OutboxMessage> OutboxMessageForAsync(Guid entryId, CancellationToken ct)
    {
        await using var scope = sqlServer.CreateScope();
        return await scope.Db.OutboxMessages.SingleAsync(m => m.Payload.Contains(entryId.ToString()), ct);
    }
}
