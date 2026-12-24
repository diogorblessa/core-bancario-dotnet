using CoreBanking.Testing.Database;

namespace CoreBanking.Ledger.IntegrationTests.Database;

// sqlcmd stops at a variable that has no value. The helper does the same, before it connects, so a fixture that forgets
// one never runs the script with the variable's name as a password or a database name.
public sealed class DatabaseInitScriptTests
{
    [Fact]
    public async Task RunAsync_WithAVariableMissing_FailsBeforeConnecting()
    {
        var variables = TestLogins.ScriptVariables("Ledger", "Reconciliation")
            .Where(variable => variable.Key != "CoreBankingApiPassword")
            .ToDictionary();

        // Nothing listens on port 1: reaching the connection would fail with a SqlException instead.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseInitScript.RunAsync(
            "Server=127.0.0.1,1;Connect Timeout=1", variables, TestContext.Current.CancellationToken));

        Assert.Contains("CoreBankingApiPassword", error.Message, StringComparison.Ordinal);
    }
}
