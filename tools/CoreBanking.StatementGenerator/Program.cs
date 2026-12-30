using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Auth.Client;
using CoreBanking.StatementGenerator;

// Usage: --date yyyy-MM-dd --client-secret secret [--api http://localhost:8080] [--drop N] [--mismatch N] [--extra N]
//        [--output file.csv] [--token-url url] [--client-id id]
// The secret can also come from the variable COREBANKING_CLIENT_SECRET.
// Exit codes: 0 written, 1 bad arguments or API error, 2 more divergences than entries.
const string SettlementAccount = "1.1.2";
const int PageSize = 200;
string[] knownOptions = ["api", "date", "drop", "mismatch", "extra", "output", "token-url", "client-id", "client-secret"];

var options = new Dictionary<string, string>(StringComparer.Ordinal);
for (var i = 0; i < args.Length; i += 2)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal))
    {
        return Fail($"Unexpected argument: {args[i]}");
    }

    if (!knownOptions.Contains(args[i][2..]))
    {
        return Fail($"Unknown option: {args[i]}");
    }

    // A value that starts with "--" is the next option: the current one has no value.
    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
    {
        return Fail($"Missing value for {args[i]}");
    }

    options[args[i][2..]] = args[i + 1];
}

if (!options.TryGetValue("date", out var dateText)
    || !DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
{
    return Fail("--date yyyy-MM-dd is required.");
}

if (!TryCount("drop", out var drop) || !TryCount("mismatch", out var mismatch) || !TryCount("extra", out var extra))
{
    return Fail("--drop, --mismatch and --extra must be whole numbers, 0 or more.");
}

var api = options.GetValueOrDefault("api", "http://localhost:8080");
if (!Uri.TryCreate(api, UriKind.Absolute, out var apiUri) || apiUri.Scheme is not ("http" or "https"))
{
    return Fail($"--api must be an http or https URL: {api}");
}

var tokenUrl = options.GetValueOrDefault("token-url", "http://localhost:8180/realms/core-banking/protocol/openid-connect/token");
if (!Uri.TryCreate(tokenUrl, UriKind.Absolute, out var tokenUri) || tokenUri.Scheme is not ("http" or "https"))
{
    return Fail($"--token-url must be an http or https URL: {tokenUrl}");
}

// The variable keeps the secret out of the shell history.
var clientSecret = options.GetValueOrDefault("client-secret") ?? Environment.GetEnvironmentVariable("COREBANKING_CLIENT_SECRET");
if (string.IsNullOrWhiteSpace(clientSecret))
{
    return Fail("--client-secret or the variable COREBANKING_CLIENT_SECRET is required.");
}

var credentials = new ClientCredentialsOptions
{
    TokenEndpoint = tokenUri,
    ClientId = options.GetValueOrDefault("client-id", "core-banking-operations"),
    ClientSecret = clientSecret,
};

List<LedgerEntryDto> entries;
try
{
    entries = await FetchDayAsync(apiUri, credentials, date);
}
catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
{
    return Fail($"Could not read the ledger at {api}: {ex.Message}");
}

// Without a reference there is nothing to match the statement line against.
foreach (var skipped in entries.Where(e => string.IsNullOrWhiteSpace(e.ExternalReference)))
{
    await Console.Error.WriteLineAsync($"Skipping entry {skipped.JournalEntryId}: no external reference.");
}

var withReference = entries.Where(e => !string.IsNullOrWhiteSpace(e.ExternalReference)).ToList();

IReadOnlyList<StatementLine> lines;
try
{
    lines = StatementBuilder.Build(withReference, date, drop, mismatch, extra);
}
catch (ArgumentException ex)
{
    await Console.Error.WriteLineAsync(ex.Message);
    return 2;
}

// UTF-8 without BOM, so the first column name is read as is.
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
if (options.TryGetValue("output", out var output))
{
    try
    {
        await using var writer = new StreamWriter(output, append: false, utf8);
        StatementBuilder.WriteCsv(writer, lines);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        return Fail($"Could not write {output}: {ex.Message}");
    }
}
else
{
    Console.OutputEncoding = utf8;
    StatementBuilder.WriteCsv(Console.Out, lines);
}

return 0;

bool TryCount(string name, out int value)
{
    value = 0;
    return !options.TryGetValue(name, out var text)
        || (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0);
}

// Reads every page of the day: a page shorter than PageSize is the last one.
static async Task<List<LedgerEntryDto>> FetchDayAsync(Uri api, ClientCredentialsOptions credentials, DateOnly date)
{
    using var tokenClient = new HttpClient();
    using var http = new HttpClient(
        new ClientCredentialsHandler(credentials, tokenClient, TimeProvider.System) { InnerHandler = new HttpClientHandler() })
    {
        BaseAddress = api.AsBaseAddress(),
    };
    var all = new List<LedgerEntryDto>();
    for (var page = 1; ; page++)
    {
        var url = $"accounts/by-code/{SettlementAccount}/entries?date={date:yyyy-MM-dd}&page={page}&pageSize={PageSize}";
        var batch = await http.GetFromJsonAsync<List<LedgerEntryDto>>(url, JsonSerializerOptions.Web) ?? [];
        all.AddRange(batch);
        if (batch.Count < PageSize)
        {
            return all;
        }
    }
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
