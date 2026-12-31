using System.Reflection;

using NetArchTest.Rules;

namespace CoreBanking.ArchitectureTests;

// Modules create spans and metrics with .NET alone (ActivitySource, Meter). Who listens and where it goes is up to the host.
public class ObservabilityBoundaryTests
{
    [Theory]
    [InlineData("CoreBanking.Ledger.Domain")]
    [InlineData("CoreBanking.Ledger.Application")]
    [InlineData("CoreBanking.Ledger.Infrastructure")]
    [InlineData("CoreBanking.Ledger.Contracts")]
    [InlineData("CoreBanking.Credit.Domain")]
    [InlineData("CoreBanking.Credit.Application")]
    [InlineData("CoreBanking.Credit.Infrastructure")]
    [InlineData("CoreBanking.Credit.Contracts")]
    [InlineData("CoreBanking.Reconciliation.Domain")]
    [InlineData("CoreBanking.Reconciliation.Application")]
    [InlineData("CoreBanking.Reconciliation.Infrastructure")]
    [InlineData("CoreBanking.Reconciliation.Contracts")]
    public void ModuleAssemblies_DoNotDependOnOpenTelemetry(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOn("OpenTelemetry")
            .GetResult();

        Assert.True(
            result.IsSuccessful,
            "Types that use OpenTelemetry: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
