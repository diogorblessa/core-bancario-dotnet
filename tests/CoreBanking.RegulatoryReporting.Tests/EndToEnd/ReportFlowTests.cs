using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.RegulatoryReporting.Tests.Infrastructure;
using CoreBanking.RegulatoryReporting.Worker.Api;
using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Reporting;
using CoreBanking.RegulatoryReporting.Worker.Storage;
using CoreBanking.Testing.Auth;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Tests.EndToEnd;

// The whole path: the real API on SQL Server, the worker's job over HTTP, the report in Floci. Dates follow today:
// month M is two months ago and M+1 is last month, so both can be booked and closed now.
public sealed class ReportFlowTests(SqlServerFixture sql, FlociFixture floci)
    : IClassFixture<SqlServerFixture>, IClassFixture<FlociFixture>
{
    private static readonly DateOnly FirstPeriod = new(2026, 1, 1);

    private static readonly DateOnly MonthM = FirstOfMonth(ReportingClock.Today(TimeProvider.System)).AddMonths(-2);

    private static readonly DateOnly MonthNext = MonthM.AddMonths(1);

    [Fact]
    public async Task ClosedPeriod_ValidPortfolio_UploadsReport()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = await sql.CreateApiAsync(ct);
        using var writes = api.CreateDefaultClient(new IdempotencyKeyHandler());
        await GrantAsync(writes, MonthM.AddDays(10), ct);
        await CloseMonthsUpToAsync(writes, MonthM, ct);
        using var s3 = floci.CreateClient();

        var outcome = await CreateJob(api, s3).RunAsync(EndOfMonth(MonthM), ct);

        Assert.True(outcome.Succeeded, string.Join("; ", outcome.Errors.Select(error => error.Message)));
        Assert.Empty(outcome.Errors);
        Assert.StartsWith($"credit-position/{MonthM:yyyy-MM}/", outcome.ObjectKey, StringComparison.Ordinal);
        using var stored = await s3.GetObjectAsync(FlociFixture.BucketName, outcome.ObjectKey, ct);
        using var downloaded = new MemoryStream();
        await stored.ResponseStream.CopyToAsync(downloaded, ct);
        var bytes = downloaded.ToArray();
        // UTF-8 without a BOM: the file starts at "<?xml", and the declared hash is over exactly these bytes.
        Assert.Equal((byte)'<', bytes[0]);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), stored.Metadata["sha256"]);
        var report = XDocument.Parse(Encoding.UTF8.GetString(bytes), LoadOptions.SetLineInfo);
        Assert.Empty(XsdValidator.Validate(report));
        Assert.Equal("1000.00", report.Descendants(XName.Get("TotalOutstanding", XsdValidator.Namespace)).Single().Value);
    }

    // Focus 4: the grant reversed in an open month that is closed afterwards. The contract still owes 1000.00, the
    // ledger's 1.6.1 is back to zero, and nothing reaches the bucket.
    [Fact]
    public async Task ReversedGrant_FailsWithLedgerMismatch_AndUploadsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = await sql.CreateApiAsync(ct);
        using var writes = api.CreateDefaultClient(new IdempotencyKeyHandler());
        var grantDate = MonthM.AddDays(10);
        await GrantAsync(writes, grantDate, ct);
        await CloseMonthsUpToAsync(writes, MonthM, ct);
        var grantEntry = await GetGrantEntryAsync(writes, grantDate, ct);
        var reversal = await writes.PostAsJsonAsync(
            $"/journal-entries/{grantEntry}/reversal", new { bookingDate = MonthNext.AddDays(4) }, ct);
        await EnsureSucceededAsync(reversal, ct);
        await CloseMonthAsync(writes, MonthNext, ct);
        using var s3 = floci.CreateClient();

        var outcome = await CreateJob(api, s3).RunAsync(EndOfMonth(MonthNext), ct);

        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.ObjectKey);
        Assert.Equal(["position.ledger_mismatch"], outcome.Errors.Select(error => error.Code));
        Assert.False(await CreateStore(s3).ExistsForPeriodAsync(EndOfMonth(MonthNext), ct));
    }

    [Fact]
    public async Task OpenPeriod_FailsWithPeriodNotClosed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = await sql.CreateApiAsync(ct);
        using var writes = api.CreateDefaultClient(new IdempotencyKeyHandler());
        await GrantAsync(writes, MonthM.AddDays(10), ct);
        using var s3 = floci.CreateClient();

        var outcome = await CreateJob(api, s3).RunAsync(EndOfMonth(MonthNext), ct);

        Assert.False(outcome.Succeeded);
        Assert.Equal(["period.not_closed"], outcome.Errors.Select(error => error.Code));
        Assert.False(await CreateStore(s3).ExistsForPeriodAsync(EndOfMonth(MonthNext), ct));
    }

    // The job as the worker builds it, with an HttpClient pointed at the API in memory and the worker's only role.
    private static ReportJob CreateJob(ReportApiFactory api, Amazon.S3.IAmazonS3 s3) =>
        new(new CoreBankingApiClient(api.CreateClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, ["reporting"]))),
            CreateStore(s3),
            TimeProvider.System,
            Options.Create(new ReportingOptions { InstitutionCode = "99999999" }),
            NullLogger<ReportJob>.Instance);

    private static S3ReportStore CreateStore(Amazon.S3.IAmazonS3 s3) =>
        new(s3, Options.Create(new S3Options { BucketName = FlociFixture.BucketName }));

    // 1000.00 in two installments of 500.00, the first due a month after the grant.
    private static async Task GrantAsync(HttpClient writes, DateOnly grantDate, CancellationToken ct)
    {
        var customer = await writes.CreateCustomerAsync(ct);
        var response = await writes.PostAsJsonAsync("/loans", new
        {
            customerId = customer.CustomerId,
            principal = 1000.00m,
            grantDate,
            installments = new[]
            {
                new { dueDate = grantDate.AddMonths(1), amount = 500.00m },
                new { dueDate = grantDate.AddMonths(2), amount = 500.00m },
            },
        }, ct);
        await EnsureSucceededAsync(response, ct);
    }

    // The ledger closes months in order, from the first one of its calendar.
    private static async Task CloseMonthsUpToAsync(HttpClient writes, DateOnly lastMonth, CancellationToken ct)
    {
        for (var month = FirstPeriod; month <= lastMonth; month = month.AddMonths(1))
        {
            await CloseMonthAsync(writes, month, ct);
        }
    }

    private static async Task CloseMonthAsync(HttpClient writes, DateOnly month, CancellationToken ct)
    {
        var response = await writes.PostAsync(
            $"/periods/{month.ToString("yyyy-MM", CultureInfo.InvariantCulture)}/close", content: null, ct);
        await EnsureSucceededAsync(response, ct);
    }

    // The grant is the only entry on 1.6.1 that day.
    private static async Task<Guid> GetGrantEntryAsync(HttpClient client, DateOnly grantDate, CancellationToken ct)
    {
        var entries = await client.GetFromJsonAsync<List<DayEntry>>(
            $"/accounts/by-code/1.6.1/entries?date={grantDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", ct);

        return Assert.Single(entries!).JournalEntryId;
    }

    // A setup step that fails shows the API's ProblemDetails, not just the status code.
    private static async Task EnsureSucceededAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.True(response.IsSuccessStatusCode,
            $"{(int)response.StatusCode} on {response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync(ct)}");
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static DateOnly EndOfMonth(DateOnly month) => month.AddMonths(1).AddDays(-1);

    // Only the field the test needs from GET /accounts/by-code/{code}/entries.
    private sealed record DayEntry(Guid JournalEntryId);
}
