using DotNet.Testcontainers.Containers;

using Testcontainers.MsSql;

namespace CoreBanking.Testing.Database;

// The SQL Server of every fixture, same image as the compose. The SQL Server 2025 image sometimes crashes while it
// starts, more often when several start together: https://github.com/microsoft/mssql-docker/issues/974. Microsoft
// announced the fix for CU12. Until the project uses it, a container that crashes is replaced by a new one.
public static class SqlServerContainer
{
    private const int MaxAttempts = 3;

    public static MsSqlBuilder NewBuilder() =>
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901");

    public static Task<MsSqlContainer> StartAsync() => StartAsync(() => NewBuilder().Build());

    // Only a container that stopped by itself is replaced. Any other failure, and the last crash, reach the caller.
    public static async Task<MsSqlContainer> StartAsync(Func<MsSqlContainer> create)
    {
        for (var attempt = 1; ; attempt++)
        {
            var container = create();
            try
            {
                await container.StartAsync();

                return container;
            }
            catch (ContainerNotRunningException ex)
            {
                await container.DisposeAsync();
                if (attempt == MaxAttempts)
                {
                    throw;
                }

                // Shows in the CI log how often it happens.
                await Console.Error.WriteLineAsync($"SQL Server crashed while starting (attempt {attempt} of {MaxAttempts}): {ex.Message}");
            }
        }
    }
}
