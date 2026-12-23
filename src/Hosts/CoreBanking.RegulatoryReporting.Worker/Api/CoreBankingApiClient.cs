using System.Globalization;
using System.Net.Http.Json;

using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Worker.Api;

// The worker's only door to the core: read-only calls to the API. The HttpClient comes from IHttpClientFactory, already
// with BaseAddress and the resilience pipeline (retry, timeout, circuit breaker), so a non-2xx answer here means the
// retries ran out: GetFromJsonAsync throws HttpRequestException.
public sealed class CoreBankingApiClient(HttpClient http)
{
    // The largest page GET /loans accepts.
    private const int PageSize = 200;

    public async Task<bool> IsPeriodClosedAsync(string period, CancellationToken ct) =>
        (await GetAsync<PeriodResponse>($"/periods/{period}", ct)).IsClosed;

    // Reads page after page until one comes back incomplete.
    public async Task<IReadOnlyList<LoanSnapshot>> GetLoansAsync(DateOnly asOf, CancellationToken ct)
    {
        var loans = new List<LoanSnapshot>();
        for (var page = 1; ; page++)
        {
            var batch = await GetAsync<List<LoanSnapshot>>(
                string.Create(CultureInfo.InvariantCulture, $"/loans?asOf={asOf:yyyy-MM-dd}&page={page}&pageSize={PageSize}"), ct);
            loans.AddRange(batch);

            if (batch.Count < PageSize)
            {
                return loans;
            }
        }
    }

    public async Task<decimal> GetAccountBalanceAsync(string code, DateOnly asOf, CancellationToken ct) =>
        (await GetAsync<BalanceResponse>(
            string.Create(CultureInfo.InvariantCulture, $"/accounts/by-code/{code}/balance?asOf={asOf:yyyy-MM-dd}"), ct)).Balance;

    private async Task<T> GetAsync<T>(string path, CancellationToken ct) =>
        await http.GetFromJsonAsync<T>(path, ct) ?? throw new InvalidOperationException($"Empty body from GET {path}.");

    // Only the fields the worker reads; the deserializer ignores the rest.
    private sealed record PeriodResponse(bool IsClosed);

    private sealed record BalanceResponse(decimal Balance);
}
