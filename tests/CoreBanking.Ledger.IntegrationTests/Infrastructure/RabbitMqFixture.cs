using RabbitMQ.Client;

using Testcontainers.RabbitMq;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// One RabbitMQ container for every test in the collection, same image as the compose.
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container =
        new RabbitMqBuilder("rabbitmq:4.4.1-management@sha256:73dca939cbad888a3111f3db20800f1d30d6c66cae55339423bbfa4e7a425fb7").Build();

    // AMQP URI (amqp://user:password@host:port/), the format of ConnectionStrings:RabbitMq.
    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public Task<IConnection> ConnectAsync(CancellationToken ct) =>
        new ConnectionFactory { Uri = new Uri(ConnectionString) }.CreateConnectionAsync(ct);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
