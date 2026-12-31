using CoreBanking.Testing.Database;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Testcontainers.MsSql;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// Containers with another entrypoint, so no test here waits for a real SQL Server.
public sealed class SqlServerContainerTests
{
    [Fact]
    public async Task CrashAtStartup_StartsANewContainer()
    {
        var created = 0;

        await using var container = await SqlServerContainer.StartAsync(() => ++created == 1 ? Crashing() : Running());

        Assert.Equal(2, created);
        Assert.Equal(TestcontainersStates.Running, container.State);
    }

    [Fact]
    public async Task CrashOnEveryAttempt_Throws()
    {
        var created = 0;

        await Assert.ThrowsAsync<ContainerNotRunningException>(() => SqlServerContainer.StartAsync(() =>
        {
            created++;

            return Crashing();
        }));

        Assert.Equal(3, created);
    }

    // Exits with code 1 a little after it starts, as SQL Server does when it crashes. Without the wait it could be gone
    // before Testcontainers reads its ports, which is another failure.
    private static MsSqlContainer Crashing() =>
        SqlServerContainer.NewBuilder().WithEntrypoint("/bin/bash", "-c", "sleep 2; exit 1").Build();

    private static MsSqlContainer Running() =>
        SqlServerContainer.NewBuilder()
            .WithEntrypoint("sleep", "infinity")
            .WithWaitStrategy(Wait.ForUnixContainer())
            .Build();
}
