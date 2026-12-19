using System.Reflection;

using NetArchTest.Rules;

namespace CoreBanking.ArchitectureTests;

public class ModuleBoundaryTests
{
    // Loaded by name: a project with no types yet still has its assembly in the output folder.
    [Theory]
    [InlineData("CoreBanking.Reconciliation.Domain")]
    [InlineData("CoreBanking.Reconciliation.Application")]
    [InlineData("CoreBanking.Reconciliation.Infrastructure")]
    [InlineData("CoreBanking.Reconciliation.Contracts")]
    // The host of the extracted service: it reads the ledger only through the event in Ledger.Contracts.
    [InlineData("CoreBanking.Reconciliation.Service")]
    public void ReconciliationAssemblies_DependOnlyOnLedgerContracts(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOnAny(
                "CoreBanking.Ledger.Domain",
                "CoreBanking.Ledger.Application",
                "CoreBanking.Ledger.Infrastructure")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    [Theory]
    [InlineData("CoreBanking.Ledger.Domain")]
    [InlineData("CoreBanking.Ledger.Application")]
    [InlineData("CoreBanking.Ledger.Infrastructure")]
    [InlineData("CoreBanking.Ledger.Contracts")]
    // The ledger's host: since the extraction it no longer hosts the reconciliation.
    [InlineData("CoreBanking.Api")]
    public void LedgerAssemblies_DoNotDependOnReconciliation(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOn("CoreBanking.Reconciliation")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    private static string FailingTypes(NetArchTest.Rules.TestResult result) =>
        "Types crossing the module boundary: " + string.Join(", ", result.FailingTypeNames ?? []);
}
