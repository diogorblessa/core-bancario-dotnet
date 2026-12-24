using Amazon.Runtime;
using Amazon.S3;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace CoreBanking.RegulatoryReporting.Tests.Infrastructure;

// One Floci container per test class, same image as the compose, with the bucket that floci-init creates there.
public sealed class FlociFixture : IAsyncLifetime
{
    public const string BucketName = "regulatory-reports";

    private const ushort Port = 4566;

    // The image ships its own HEALTHCHECK, so the wait strategy just follows it.
    private readonly IContainer _container = new ContainerBuilder("floci/floci:2.7.0@sha256:a1e100040c3930a17ac3cf475a26688bd9c11b87ddfed37a3064259312338687")
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy())
        .Build();

    public string ServiceUrl => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}";

    // Floci accepts any non-empty credentials. Path-style: the bucket goes in the path, not in the host name.
    public AmazonS3Client CreateClient() =>
        new(new BasicAWSCredentials("test", "test"),
            new AmazonS3Config { ServiceURL = ServiceUrl, ForcePathStyle = true });

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        using var s3 = CreateClient();
        await s3.PutBucketAsync(BucketName);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
