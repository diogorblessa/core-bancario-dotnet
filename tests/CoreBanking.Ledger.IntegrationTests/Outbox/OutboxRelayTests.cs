using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Observability;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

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
        await using (var metrics = NewMetrics())
        await using (var crashing = CreateRelay(
            rabbitMq.ConnectionString, failingServices.GetRequiredService<IServiceScopeFactory>(),
            time: new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(10)), metrics: metrics))
        {
            using var age = CollectAge(metrics);
            await Assert.ThrowsAsync<InvalidOperationException>(() => crashing.PublishPendingAsync(ct));

            // Published but not saved: it is still pending.
            Assert.True(Read(age) > 0);
        }

        var outbox = await OutboxMessageForAsync(entryId, ct);
        Assert.Null(outbox.ProcessedAt);
        await DrainAsync(relay, ct);

        var deliveries = (await ReadAllAsync(channel, queue, ct)).Count(m => m.Properties.MessageId == outbox.Id.ToString());
        Assert.Equal(2, deliveries);
        Assert.NotNull((await OutboxMessageForAsync(entryId, ct)).ProcessedAt);
    }

    // The request ended before the relay runs, so only the outbox row can lead from one to the other.
    [Fact]
    public async Task PendingMessage_IsPublishedInTheTraceOfItsRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = RecordSpans();
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var (entryId, request) = await DepositInRequestAsync(ct);
        await relay.PublishPendingAsync(ct);

        var outbox = await OutboxMessageForAsync(entryId, ct);
        Assert.Equal(request.Id, outbox.TraceParent);
        var relaySpan = Assert.Single(spans.Spans, s => s.Source == OutboxRelay.TelemetryName && s.TraceId == request.TraceId.ToHexString());
        Assert.Equal(request.SpanId.ToHexString(), relaySpan.ParentSpanId);
        var publish = Assert.Single(spans.Spans, s => s.Kind == ActivityKind.Producer && s.ParentSpanId == relaySpan.SpanId);
        var delivered = Assert.Single(await ReadAllAsync(channel, queue, ct), m => m.Properties.MessageId == outbox.Id.ToString());
        Assert.StartsWith($"00-{publish.TraceId}-{publish.SpanId}-", TraceParentHeader(delivered.Properties), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DepositsInTheSameBatch_StayInTheirOwnTraces()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = RecordSpans();
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var (_, first) = await DepositInRequestAsync(ct);
        var (_, second) = await DepositInRequestAsync(ct);
        Assert.Equal(2, await relay.PublishPendingAsync(ct));

        Assert.All([first, second], request =>
        {
            var relaySpan = Assert.Single(
                spans.Spans, s => s.Source == OutboxRelay.TelemetryName && s.TraceId == request.TraceId.ToHexString());
            Assert.Equal(request.SpanId.ToHexString(), relaySpan.ParentSpanId);
        });
    }

    // Rows from before the column, or a value nobody can read: the event goes out all the same, in a trace of its own.
    [Theory]
    [InlineData(null)]
    [InlineData("not-a-traceparent")]
    [InlineData("00-00000000000000000000000000000000-0000000000000000-01")]
    public async Task UnusableTraceParent_IsPublishedInANewTrace(string? stored)
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = RecordSpans();
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        var (entryId, request) = await DepositInRequestAsync(ct);
        await using (var scope = sqlServer.CreateScope())
        {
            await scope.Db.OutboxMessages.Where(m => m.Payload.Contains(entryId.ToString()))
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.TraceParent, stored), ct);
        }

        Assert.Equal(1, await relay.PublishPendingAsync(ct));

        var outbox = await OutboxMessageForAsync(entryId, ct);
        Assert.NotNull(outbox.ProcessedAt);
        var delivered = Assert.Single(await ReadAllAsync(channel, queue, ct), m => m.Properties.MessageId == outbox.Id.ToString());
        Assert.True(ActivityContext.TryParse(TraceParentHeader(delivered.Properties), null, out var context));
        Assert.NotEqual(request.TraceId, context.TraceId);
        Assert.Single(spans.Spans, s => s.Source == OutboxRelay.TelemetryName && s.TraceId == context.TraceId.ToHexString());
    }

    [Fact]
    public async Task DepositWithoutActivity_StoresNoTraceParent()
    {
        var ct = TestContext.Current.CancellationToken;
        Activity.Current = null;

        var entryId = (await DepositAsync(1, ct))[0];

        Assert.Null((await OutboxMessageForAsync(entryId, ct)).TraceParent);
    }

    // The older id format has no fixed size. Stored, it would not fit the column, and the deposit would fail with it.
    [Fact]
    public async Task ActivityWithoutW3CId_StoresNoTraceParent()
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new Activity("request")
            .SetIdFormat(ActivityIdFormat.Hierarchical).SetParentId($"|{new string('a', 200)}.").Start();
        Assert.True(request.Id!.Length > OutboxMessage.TraceParentLength);

        var entryId = (await DepositAsync(1, ct))[0];

        Assert.Null((await OutboxMessageForAsync(entryId, ct)).TraceParent);
    }

    // The relay looks every second. A span for each look would bury the deposits.
    [Fact]
    public async Task NothingPending_StartsNoSpan()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);

        using var spans = RecordSpans();
        Assert.Equal(0, await relay.PublishPendingAsync(ct));

        Assert.Empty(spans.Spans);
    }

    // The warning is what someone finds first: its TraceId must lead to the deposit that is stuck.
    [Fact]
    public async Task NoQueueBound_FailureIsLoggedInTheTraceOfTheRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = RecordSpans();
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        var logger = new TraceIdLogger();
        await using var relay = CreateRelay(rabbitMq.ConnectionString, logger: logger);
        await DrainAsync(relay, ct);
        await channel.QueueDeleteAsync(queue, cancellationToken: ct);

        var (_, request) = await DepositInRequestAsync(ct);
        Assert.Equal(0, await relay.PublishPendingAsync(ct));

        var traceId = request.TraceId.ToHexString();
        var line = Assert.Single(logger.Lines);
        Assert.Contains("not published", line.Message, StringComparison.Ordinal);
        Assert.Equal(traceId, line.TraceId);
        Assert.Equal(
            ActivityStatusCode.Error,
            Assert.Single(spans.Spans, s => s.Source == OutboxRelay.TelemetryName && s.TraceId == traceId).Status);
    }

    // The failure comes before any publish, when the relay connects. It is the message at the head that waits.
    [Fact]
    public async Task BrokerDown_FailureIsLoggedInTheTraceOfTheRequest()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = RecordSpans();
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var relay = CreateRelay(rabbitMq.ConnectionString);
        await DrainAsync(relay, ct);
        var logger = new TraceIdLogger();
        await using var relayWithoutBroker = CreateRelay("amqp://guest:guest@127.0.0.1:1", logger: logger);

        var (_, request) = await DepositInRequestAsync(ct);
        Assert.Equal(0, await relayWithoutBroker.PublishPendingAsync(ct));

        Assert.Equal(request.TraceId.ToHexString(), Assert.Single(logger.Lines).TraceId);
    }

    // The age is worked out when it is read, so it keeps growing even if the relay's loop is stuck.
    [Fact]
    public async Task OldestPendingAge_GrowsWhileNothingIsPublishedAndReturnsToZero()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var queue = await BindQueueAsync(channel, ct);
        var time = new FakeTimeProvider();
        await using var metrics = NewMetrics();
        await using var relay = CreateRelay(rabbitMq.ConnectionString, time: time, metrics: metrics);
        using var age = CollectAge(metrics);
        await DrainAsync(relay, ct);
        Assert.Equal(0, Read(age));

        await channel.QueueDeleteAsync(queue, cancellationToken: ct);
        await DepositAsync(1, ct);
        time.SetUtcNow(DateTimeOffset.UtcNow.AddSeconds(10));
        Assert.Equal(0, await relay.PublishPendingAsync(ct));
        var first = Read(age);
        time.Advance(TimeSpan.FromSeconds(40));
        var second = Read(age);

        Assert.True(first >= 10);
        Assert.Equal(first + 40, second, precision: 3);

        await BindQueueAsync(channel, ct);
        Assert.Equal(1, await relay.PublishPendingAsync(ct));
        Assert.Equal(0, Read(age));
    }

    // A full batch says nothing about what is behind it. Zero there would hide a backlog.
    [Fact]
    public async Task OldestPendingAge_AfterAFullBatch_IsNotZero()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await BindQueueAsync(channel, ct);
        await using var metrics = NewMetrics();
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(10));
        await using var relay = CreateRelay(rabbitMq.ConnectionString, time: time, metrics: metrics);
        using var age = CollectAge(metrics);
        await DrainAsync(relay, ct);
        await DepositAsync(OutboxRelay.BatchSize + 1, ct);

        Assert.Equal(OutboxRelay.BatchSize, await relay.PublishPendingAsync(ct));
        Assert.True(Read(age) > 0);

        Assert.Equal(1, await relay.PublishPendingAsync(ct));
        Assert.Equal(0, Read(age));
    }

    // Without an answer from the database, nobody knows if the outbox is empty. Zero would say that it is.
    [Fact]
    public async Task OldestPendingAge_WhileTheDatabaseDoesNotAnswer_Grows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var noDatabase = new ServiceCollection()
            .AddDbContext<LedgerDbContext>(options => options.UseSqlServer("Server=127.0.0.1,1;Connect Timeout=1;Encrypt=False"))
            .BuildServiceProvider();
        var time = new FakeTimeProvider();
        await using var metrics = NewMetrics();
        await using var relay = CreateRelay(
            rabbitMq.ConnectionString, noDatabase.GetRequiredService<IServiceScopeFactory>(), time: time, metrics: metrics);
        using var age = CollectAge(metrics);

        await Assert.ThrowsAnyAsync<Exception>(() => relay.PublishPendingAsync(ct));
        time.Advance(TimeSpan.FromSeconds(40));
        await Assert.ThrowsAnyAsync<Exception>(() => relay.PublishPendingAsync(ct));

        Assert.Equal(40, Read(age), precision: 3);
    }

    // A relay inside the in-memory API would publish, or record failures, while these tests run.
    [Fact]
    public void ApiUnderTest_RunsNoCoreBankingHostedService()
    {
        var hosted = sqlServer.ApiServices.GetServices<IHostedService>();

        Assert.DoesNotContain(hosted, s => s.GetType().Assembly.GetName().Name!.StartsWith("CoreBanking.", StringComparison.Ordinal));
    }

    private OutboxRelay CreateRelay(
        string rabbitMqConnectionString, IServiceScopeFactory? scopes = null, ILogger<OutboxRelay>? logger = null,
        TimeProvider? time = null, ServiceProvider? metrics = null) => new(
        scopes ?? sqlServer.Scopes,
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:RabbitMq"] = rabbitMqConnectionString })
            .Build(),
        time ?? TimeProvider.System,
        (metrics ?? NewMetrics()).GetRequiredService<IMeterFactory>(),
        logger ?? NullLogger<OutboxRelay>.Instance);

    // One meter factory per relay: a test reads only its own.
    private static ServiceProvider NewMetrics() => new ServiceCollection().AddMetrics().BuildServiceProvider();

    private static MetricCollector<double> CollectAge(ServiceProvider metrics) =>
        new(metrics.GetRequiredService<IMeterFactory>(), OutboxRelay.TelemetryName, "corebanking.outbox.oldest_pending.age");

    private static double Read(MetricCollector<double> collector)
    {
        collector.RecordObservableInstruments();
        return collector.LastMeasurement!.Value;
    }

    private static SpanRecorder RecordSpans() =>
        new(OutboxRelay.TelemetryName, "RabbitMQ.Client.Publisher", "RabbitMQ.Client.Subscriber");

    // RabbitMQ sends header texts as bytes.
    private static string TraceParentHeader(IReadOnlyBasicProperties properties) =>
        Encoding.UTF8.GetString((byte[])properties.Headers!["traceparent"]!);

    // A deposit inside an activity, as ASP.NET Core opens for each request. It is over when this returns.
    private async Task<(Guid EntryId, Activity Request)> DepositInRequestAsync(CancellationToken ct)
    {
        using var request = new Activity("request") { ActivityTraceFlags = ActivityTraceFlags.Recorded }.Start();

        return ((await DepositAsync(1, ct))[0], request);
    }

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

    // The trace each line was written in, which is what the console and the log exporter put on it.
    private sealed class TraceIdLogger : ILogger<OutboxRelay>
    {
        private readonly ConcurrentQueue<(string Message, string? TraceId)> _lines = new();

        public IReadOnlyCollection<(string Message, string? TraceId)> Lines => _lines;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lines.Enqueue((formatter(state, exception), Activity.Current?.TraceId.ToHexString()));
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
