using System.Text.RegularExpressions;

using Microsoft.Data.SqlClient;

namespace CoreBanking.Testing.Database;

// Runs db/init/init.sql as the compose's db-init runs it with sqlcmd: each $(Name) becomes its value, a $(Name) with no
// value stops it before it connects, and each batch between GO lines is a command of its own, all on one connection, so
// a USE holds for the batches after it.
public static partial class DatabaseInitScript
{
    public static async Task RunAsync(
        string adminConnectionString, IReadOnlyDictionary<string, string> variables, CancellationToken ct)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", "init.sql"), ct);
        foreach (var (name, value) in variables)
        {
            script = script.Replace($"$({name})", value, StringComparison.Ordinal);
        }

        var missing = Variable().Match(script);
        if (missing.Success)
        {
            throw new InvalidOperationException($"The init script's variable {missing.Value} has no value.");
        }

        await using var connection = new SqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);

        foreach (var batch in BatchSeparator().Split(script).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BatchSeparator();

    [GeneratedRegex(@"\$\(\w+\)")]
    private static partial Regex Variable();
}
