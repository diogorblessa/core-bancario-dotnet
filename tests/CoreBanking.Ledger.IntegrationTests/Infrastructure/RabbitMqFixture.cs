using RabbitMQ.Client;

using Testcontainers.RabbitMq;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// One RabbitMQ container for every test in the collection, same image as the compose.
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container =
        new RabbitMqBuilder("rabbitmq:4-management").Build();

    // AMQP URI (amqp://user:password@host:port/), the format of ConnectionStrings:RabbitMq.
    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public Task<IConnection> ConnectAsync(CancellationToken ct) =>
        new ConnectionFactory { Uri = new Uri(ConnectionString) }.CreateConnectionAsync(ct);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
