using System.Text;

using RabbitMQ.Client;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

[Collection(SqlServerCollection.Name)]
public sealed class RabbitMqFixtureTests(RabbitMqFixture rabbitMq)
{
    [Fact]
    public async Task PublishAndConsume_RoundTrips()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        // Server-named, exclusive queue: it disappears when the connection closes.
        var queue = await channel.QueueDeclareAsync(cancellationToken: ct);

        // The default exchange ("") delivers to the queue named by the routing key.
        await channel.BasicPublishAsync(exchange: "", routingKey: queue.QueueName, body: Encoding.UTF8.GetBytes("ping"), cancellationToken: ct);

        var message = await channel.BasicGetAsync(queue.QueueName, autoAck: true, ct);

        Assert.NotNull(message);
        Assert.Equal("ping", Encoding.UTF8.GetString(message.Body.Span));
    }
}
