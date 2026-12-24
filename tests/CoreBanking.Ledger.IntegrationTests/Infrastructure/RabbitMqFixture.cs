using RabbitMQ.Client;

using Testcontainers.RabbitMq;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// One RabbitMQ container for every test in the collection, same image as the compose.
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container =
        new RabbitMqBuilder("rabbitmq:4.4.2-management@sha256:55a4d0c7057da93a9888eaba861745a673c863b6fd161e2bb01f0de4802c1df5").Build();

    // AMQP URI (amqp://user:password@host:port/), the format of ConnectionStrings:RabbitMq.
    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public Task<IConnection> ConnectAsync(CancellationToken ct) =>
        new ConnectionFactory { Uri = new Uri(ConnectionString) }.CreateConnectionAsync(ct);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
