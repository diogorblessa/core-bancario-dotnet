using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Domain;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Observability;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using RabbitMQ.Client;

namespace CoreBanking.Reconciliation.IntegrationTests.Messaging;

// The consumer runs against the real broker, with a fake processor that fails on purpose. Every test empties the
// three queues first, so messages left by other tests never get in the way.
[Collection(ReconciliationCollection.Name)]
public sealed class RetryAndDlqTests(ReconciliationFixture fixture)
{
    // Two retry delays of 5 seconds, plus slack.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task TransientFailure_IsRetriedThenSucceeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(call => call == 1 ? new InvalidOperationException("database is down") : null);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);

        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, Guid.NewGuid().ToString(), Body(), ct);
            await WaitUntilAsync(() => processor.Calls.Count >= 2, ct);
        });

        Assert.Equal(2, processor.Calls.Count);
        Assert.Equal(0u, await channel.MessageCountAsync(ReconciliationTopology.DeadLetterQueue, ct));

        // Waited in the retry queue, not sent back at once. Small slack for clock and broker timing.
        var times = processor.CallTimes.ToArray();
        Assert.True(times[1] - times[0] >= ReconciliationTopology.RetryDelay - TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task PersistentFailure_GoesToDlqAfter3Attempts()
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(_ => new InvalidOperationException("database is down"));
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid().ToString();

        BasicGetResult? dead = null;
        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, messageId, Body(), ct);
            dead = await WaitForDeadLetterAsync(channel, messageId, ct);
        });

        Assert.Equal(3, processor.Calls.Count);
        var headers = dead!.BasicProperties.Headers!;
        Assert.Equal(2, Convert.ToInt32(headers[ReconciliationTopology.RetryCountHeader]));
        Assert.Equal("database is down", Encoding.UTF8.GetString((byte[])headers[ReconciliationTopology.LastErrorHeader]!));
    }

    [Fact]
    public async Task RetriedMessage_KeepsMessageId()
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(call => call == 1 ? new InvalidOperationException("database is down") : null);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid();

        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, messageId.ToString(), Body(), ct);
            await WaitUntilAsync(() => processor.Calls.Count >= 2, ct);
        });

        Assert.Equal([messageId, messageId], processor.Calls);
    }

    // The copy is published while the delivery is handled, so the second attempt must be in the same trace.
    [Fact]
    public async Task RetriedMessage_StaysInTheSameTrace()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = new SpanRecorder("RabbitMQ.Client.Publisher", "RabbitMQ.Client.Subscriber");
        var processor = new FakeProcessor(call => call == 1 ? new InvalidOperationException("database is down") : null);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        using var request = new Activity("request") { ActivityTraceFlags = ActivityTraceFlags.Recorded };

        await RunConsumerAsync(processor, ct, async () =>
        {
            request.Start();
            await PublishAsync(channel, Guid.NewGuid().ToString(), Body(), ct);
            request.Stop();
            await WaitUntilAsync(() => processor.Calls.Count >= 2, ct);
        });

        Assert.Equal([request.TraceId, request.TraceId], processor.TraceIds);
    }

    // The copy carries the old headers: the new traceparent must replace the one that came with the message.
    [Fact]
    public async Task DeadLetteredMessage_StaysInTheSameTrace()
    {
        var ct = TestContext.Current.CancellationToken;
        using var spans = new SpanRecorder("RabbitMQ.Client.Publisher", "RabbitMQ.Client.Subscriber");
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid().ToString();
        using var request = new Activity("request") { ActivityTraceFlags = ActivityTraceFlags.Recorded };

        BasicGetResult? dead = null;
        await RunConsumerAsync(new FakeProcessor(_ => null), ct, async () =>
        {
            request.Start();
            await PublishAsync(channel, messageId, "not json"u8.ToArray(), ct);
            request.Stop();
            dead = await WaitForDeadLetterAsync(channel, messageId, ct);
        });

        // Each publish span ends at its confirm, in any order. The one of the copy is not a child of the request.
        var traceId = request.TraceId.ToHexString();
        bool IsOfTheCopy(CapturedSpan s) =>
            s.TraceId == traceId && s.Kind == ActivityKind.Producer && s.ParentSpanId != request.SpanId.ToHexString();
        await WaitUntilAsync(() => spans.Spans.Any(IsOfTheCopy), ct);
        var toDeadLetter = Assert.Single(spans.Spans, IsOfTheCopy);
        Assert.StartsWith(
            $"00-{traceId}-{toDeadLetter.SpanId}-",
            Encoding.UTF8.GetString((byte[])dead!.BasicProperties.Headers!["traceparent"]!),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task PoisonMessage_GoesToDlqImmediately()
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(_ => null);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid().ToString();

        BasicGetResult? dead = null;
        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, messageId, Encoding.UTF8.GetBytes("not json"), ct);
            dead = await WaitForDeadLetterAsync(channel, messageId, ct);
        });

        Assert.NotNull(dead);
        Assert.Empty(processor.Calls);
    }

    // JSON that deserializes but is not a complete event: poison too, so it never spends retries or gets stored with
    // default values such as the date 0001-01-01.
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"journalEntryId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","recordedAt":"2026-12-18T10:00:00Z","externalReference":"DEP-1","reversalOf":null,"lines":[{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"1.1.2","side":"Debit","amount":10.00},{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"4.1.1.000001","side":"Credit","amount":10.00}]}""")]
    [InlineData("""{"journalEntryId":"00000000-0000-0000-0000-000000000000","bookingDate":"2026-12-18","recordedAt":"2026-12-18T10:00:00Z","externalReference":"DEP-1","reversalOf":null,"lines":[{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"1.1.2","side":"Debit","amount":10.00},{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"4.1.1.000001","side":"Credit","amount":10.00}]}""")]
    [InlineData("""{"journalEntryId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","bookingDate":"2026-12-18","recordedAt":"2026-12-18T10:00:00Z","externalReference":"DEP-1","reversalOf":null,"lines":null}""")]
    [InlineData("""{"journalEntryId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","bookingDate":"2026-12-18","recordedAt":"2026-12-18T10:00:00Z","externalReference":"DEP-1","reversalOf":null,"lines":[{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"1.1.2","side":"debit","amount":10.00},{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"4.1.1.000001","side":"Credit","amount":10.00}]}""")]
    [InlineData("""{"journalEntryId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","bookingDate":"2026-12-18","recordedAt":"2026-12-18T10:00:00Z","externalReference":"DEP-1","reversalOf":null,"lines":[{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"1.1.2","side":"Debit","amount":0},{"accountId":"6f1c0c3e-8a51-4a3a-9a59-0d6f3c1e2b11","accountCode":"4.1.1.000001","side":"Credit","amount":0}]}""")]
    public async Task IncompleteEvent_GoesToDlqImmediately(string body)
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(_ => null);
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid().ToString();

        BasicGetResult? dead = null;
        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, messageId, Encoding.UTF8.GetBytes(body), ct);
            dead = await WaitForDeadLetterAsync(channel, messageId, ct);
        });

        Assert.Empty(processor.Calls);
        Assert.Equal(0, Convert.ToInt32(dead!.BasicProperties.Headers![ReconciliationTopology.RetryCountHeader]));
    }

    [Fact]
    public async Task PermanentFailure_GoesToDlqImmediately()
    {
        var ct = TestContext.Current.CancellationToken;
        var processor = new FakeProcessor(_ =>
            new ReconciliationException("ledger_item.external_reference_required", "External reference is required."));
        await using var connection = await fixture.ConnectToRabbitMqAsync(ct);
        await using var channel = await OpenCleanChannelAsync(connection, ct);
        var messageId = Guid.NewGuid().ToString();

        BasicGetResult? dead = null;
        await RunConsumerAsync(processor, ct, async () =>
        {
            await PublishAsync(channel, messageId, Body(), ct);
            dead = await WaitForDeadLetterAsync(channel, messageId, ct);
        });

        Assert.NotNull(dead);
        Assert.Single(processor.Calls);
    }

    // Declares the topology the consumer uses and empties its queues.
    private static async Task<IChannel> OpenCleanChannelAsync(IConnection connection, CancellationToken ct)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await ReconciliationTopology.DeclareAsync(channel, ct);
        foreach (var queue in new[]
                 {
                     ReconciliationTopology.Queue, ReconciliationTopology.RetryQueue, ReconciliationTopology.DeadLetterQueue,
                 })
        {
            await channel.QueuePurgeAsync(queue, ct);
        }

        return channel;
    }

    // Starts a consumer whose only service is the fake processor, runs the test body and always stops it.
    private async Task RunConsumerAsync(FakeProcessor processor, CancellationToken ct, Func<Task> body)
    {
        await using var services = new ServiceCollection()
            .AddSingleton<IJournalEntryPostedProcessor>(processor)
            .BuildServiceProvider();
        using var consumer = new JournalEntryPostedConsumer(
            services.GetRequiredService<IServiceScopeFactory>(),
            fixture.Configuration,
            NullLogger<JournalEntryPostedConsumer>.Instance);

        await consumer.StartAsync(ct);
        try
        {
            await body();
        }
        finally
        {
            await consumer.StopAsync(CancellationToken.None);
        }
    }

    // Published like the relay does: through the ledger's exchange, with MessageId and Type.
    private static async Task PublishAsync(IChannel channel, string messageId, byte[] body, CancellationToken ct) =>
        await channel.BasicPublishAsync(
            LedgerEvents.Exchange,
            LedgerEvents.JournalEntryPostedRoutingKey,
            mandatory: true,
            new BasicProperties
            {
                MessageId = messageId,
                Type = JournalEntryPosted.EventType,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
            },
            body,
            ct);

    private static byte[] Body() =>
        JsonSerializer.SerializeToUtf8Bytes(
            new JournalEntryPosted(
                Guid.NewGuid(),
                new DateOnly(2026, 12, 18),
                DateTimeOffset.UtcNow,
                $"DEP-{Guid.NewGuid():N}",
                ReversalOf: null,
                [
                    new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", 100m),
                    new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", 100m),
                ]),
            JsonSerializerOptions.Web);

    private static async Task<BasicGetResult> WaitForDeadLetterAsync(IChannel channel, string messageId, CancellationToken ct)
    {
        BasicGetResult? found = null;
        await WaitUntilAsync(
            async () =>
            {
                found = await channel.BasicGetAsync(ReconciliationTopology.DeadLetterQueue, autoAck: true, ct);
                return found?.BasicProperties.MessageId == messageId;
            },
            ct);
        return found!;
    }

    private static Task WaitUntilAsync(Func<bool> condition, CancellationToken ct) =>
        WaitUntilAsync(() => Task.FromResult(condition()), ct);

    // Polls until the condition holds; fails the test after Timeout.
    private static async Task WaitUntilAsync(Func<Task<bool>> condition, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + Timeout;
        while (!await condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"Condition not met within {Timeout.TotalSeconds} seconds.");
            await Task.Delay(200, ct);
        }
    }

    // Fails or succeeds by call number (1 for the first call), and records the message id, the time and the trace of each call.
    private sealed class FakeProcessor(Func<int, Exception?> failureForCall) : IJournalEntryPostedProcessor
    {
        private readonly ConcurrentQueue<Guid> _calls = new();

        private readonly ConcurrentQueue<DateTimeOffset> _callTimes = new();

        private readonly ConcurrentQueue<ActivityTraceId?> _traceIds = new();

        public IReadOnlyCollection<Guid> Calls => _calls;

        public IReadOnlyCollection<DateTimeOffset> CallTimes => _callTimes;

        public IReadOnlyCollection<ActivityTraceId?> TraceIds => _traceIds;

        public Task ProcessAsync(Guid messageId, JournalEntryPosted posted, CancellationToken ct)
        {
            _callTimes.Enqueue(DateTimeOffset.UtcNow);
            _traceIds.Enqueue(Activity.Current?.TraceId);
            _calls.Enqueue(messageId);
            var failure = failureForCall(_calls.Count);
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
    }
}
