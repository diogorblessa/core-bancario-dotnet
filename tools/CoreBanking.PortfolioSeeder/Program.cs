using System.Globalization;
using System.Text.Json;

using CoreBanking.Auth.Client;
using CoreBanking.PortfolioSeeder;

// Usage: --client-secret secret [--base-url http://localhost:8080] [--seed 2026] [--token-url url] [--client-id id]
// The secret can also come from the variable COREBANKING_CLIENT_SECRET. The client needs the roles operator and supervisor.
// Fills an empty ledger with a fictitious credit portfolio, only through the API. Exit codes: 0 done, 1 bad
// arguments or API error. Running it again in the same month only replays: every write has a fixed key.
string[] knownOptions = ["base-url", "seed", "token-url", "client-id", "client-secret"];

var options = new Dictionary<string, string>(StringComparer.Ordinal);
for (var i = 0; i < args.Length; i += 2)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal) || !knownOptions.Contains(args[i][2..]))
    {
        return Fail($"Unknown argument: {args[i]}");
    }

    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
    {
        return Fail($"Missing value for {args[i]}");
    }

    options[args[i][2..]] = args[i + 1];
}

var baseUrl = options.GetValueOrDefault("base-url", "http://localhost:8080");
if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https"))
{
    return Fail($"--base-url must be an http or https URL: {baseUrl}");
}

if (!int.TryParse(options.GetValueOrDefault("seed", "2026"), NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
{
    return Fail("--seed must be a whole number, 0 or more.");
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

// The ledger's day is the day in Sao Paulo, as in LedgerClock.
var saoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, saoPaulo).DateTime);

var plan = PortfolioPlan.Build(seed, today);
using var tokenClient = new HttpClient();
using var http = new HttpClient(
    new ClientCredentialsHandler(credentials, tokenClient, TimeProvider.System) { InnerHandler = new HttpClientHandler() })
{
    BaseAddress = baseUri.AsBaseAddress(),
};
var api = new SeederApiClient(http);
var ct = CancellationToken.None;

try
{
    // Order matters: everything is booked before the periods close, and loans before their payments.
    var customers = new Dictionary<int, CreatedCustomer>();
    foreach (var customer in plan.Customers)
    {
        customers[customer.Number] = await api.CreateCustomerAsync($"seed-customer-{customer.Number}", customer, ct);
    }

    foreach (var deposit in plan.Deposits)
    {
        await api.DepositAsync(
            $"seed-deposit-{deposit.Number}", customers[deposit.CustomerNumber].AccountId, deposit, ct);
    }

    var loans = new Dictionary<int, Guid>();
    foreach (var loan in plan.Loans)
    {
        loans[loan.Number] = await api.GrantLoanAsync(
            $"seed-loan-{loan.Number}", customers[loan.CustomerNumber].CustomerId, loan, ct);
    }

    foreach (var payment in plan.Payments)
    {
        await api.PayAsync(
            $"seed-payment-{payment.LoanNumber}-{payment.InstallmentNumber}", loans[payment.LoanNumber], payment, ct);
    }

    foreach (var period in plan.PeriodsToClose)
    {
        await api.ClosePeriodAsync($"seed-close-{period}", period, ct);
    }
}
catch (Exception ex) when (ex is SeederApiException or HttpRequestException or JsonException or TaskCanceledException)
{
    return Fail($"Seeding stopped at {baseUrl}: {ex.Message}");
}

var lastClosed = plan.PeriodsToClose.Count > 0 ? plan.PeriodsToClose[^1] : "none";
Console.WriteLine(
    $"Seed {seed}: {plan.Customers.Count} customers, {plan.Deposits.Count} deposits, {plan.Loans.Count} loans, "
    + $"{plan.Payments.Count} payments; periods closed up to {lastClosed}.");

return 0;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
