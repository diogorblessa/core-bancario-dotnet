namespace CoreBanking.StatementGenerator.Tests;

public class ArgumentTests
{
    // Runs the tool's Main. No secret on the command line nor in the environment: it stops before any request.
    // The address is a port nobody listens on, never the default: a tool that went on would write to the local compose.
    [Fact]
    public void MissingClientSecret_Fails()
    {
        string[] args = ["--date", "2026-11-20", "--api", "http://127.0.0.1:1"];
        Environment.SetEnvironmentVariable("COREBANKING_CLIENT_SECRET", null);
        using var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);

        try
        {
            var exitCode = typeof(StatementBuilder).Assembly.EntryPoint!.Invoke(null, [args]);

            Assert.Equal(1, exitCode);
            Assert.Contains("--client-secret", stderr.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(original);
        }
    }
}
