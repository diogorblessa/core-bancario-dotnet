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
    [InlineData("CoreBanking.Reconciliation.Domain")]
    [InlineData("CoreBanking.Reconciliation.Application")]
    [InlineData("CoreBanking.Reconciliation.Infrastructure")]
    [InlineData("CoreBanking.Reconciliation.Contracts")]
    [InlineData("CoreBanking.Reconciliation.Service")]
    public void ReconciliationAssemblies_DoNotDependOnCredit(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOn("CoreBanking.Credit")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    [Theory]
    [InlineData("CoreBanking.Credit.Domain")]
    [InlineData("CoreBanking.Credit.Application")]
    [InlineData("CoreBanking.Credit.Infrastructure")]
    [InlineData("CoreBanking.Credit.Contracts")]
    public void CreditAssemblies_DependOnlyOnLedgerContracts(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOnAny(
                "CoreBanking.Ledger.Domain",
                "CoreBanking.Ledger.Application",
                "CoreBanking.Ledger.Infrastructure",
                "CoreBanking.Reconciliation")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    [Theory]
    [InlineData("CoreBanking.Ledger.Domain")]
    [InlineData("CoreBanking.Ledger.Application")]
    [InlineData("CoreBanking.Ledger.Infrastructure")]
    [InlineData("CoreBanking.Ledger.Contracts")]
    public void LedgerAssemblies_DoNotDependOnOtherModules(string assemblyName)
    {
        var result = Types.InAssembly(Assembly.Load(assemblyName))
            .ShouldNot()
            .HaveDependencyOnAny("CoreBanking.Reconciliation", "CoreBanking.Credit")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    // The API hosts the ledger and the credit module. Since the extraction it no longer hosts the reconciliation.
    [Fact]
    public void Api_DoesNotDependOnReconciliation()
    {
        var result = Types.InAssembly(Assembly.Load("CoreBanking.Api"))
            .ShouldNot()
            .HaveDependencyOn("CoreBanking.Reconciliation")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    // The regulatory worker is a separate process that knows the core only through the API's HTTP endpoints.
    [Fact]
    public void RegulatoryWorker_DoesNotDependOnModules()
    {
        var result = Types.InAssembly(Assembly.Load("CoreBanking.RegulatoryReporting.Worker"))
            .ShouldNot()
            .HaveDependencyOnAny("CoreBanking.Ledger", "CoreBanking.Credit", "CoreBanking.Reconciliation")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    // The API reads the files the regulatory worker writes, and the bucket is all they share.
    [Fact]
    public void Api_DoesNotDependOnRegulatoryWorker()
    {
        var result = Types.InAssembly(Assembly.Load("CoreBanking.Api"))
            .ShouldNot()
            .HaveDependencyOn("CoreBanking.RegulatoryReporting")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    // DEBT-001: idempotency, the transaction and the retry live in the ledger module, so a caller without HTTP
    // (the credit module) gets the same guarantee. The host's error handling only translates HTTP.
    [Fact]
    public void ApiErrorHandling_DoesNotUseLedgerPersistence()
    {
        var result = Types.InAssembly(Assembly.Load("CoreBanking.Api"))
            .That()
            .ResideInNamespace("CoreBanking.Api.ErrorHandling")
            .ShouldNot()
            .HaveDependencyOn("CoreBanking.Ledger.Infrastructure.Persistence")
            .GetResult();

        Assert.True(result.IsSuccessful, FailingTypes(result));
    }

    private static string FailingTypes(NetArchTest.Rules.TestResult result) =>
        "Types crossing the module boundary: " + string.Join(", ", result.FailingTypeNames ?? []);
}
