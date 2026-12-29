using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Amazon.S3;
using Amazon.S3.Model;

using CoreBanking.Api.Requests;
using CoreBanking.RegulatoryReporting.Tests.EndToEnd;
using CoreBanking.RegulatoryReporting.Tests.Infrastructure;
using CoreBanking.RegulatoryReporting.Worker.Storage;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Tests.Api;

// The API's own S3 client against a real Floci, on objects written by the worker's store: the two processes share no
// code, so this is what keeps the key and the metadata the same on both sides. Each test has its own bucket. No
// database: these routes only read the bucket.
public sealed class ReportEndpointTests(FlociFixture floci) : IClassFixture<FlociFixture>
{
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("<report>ação</report>");

    [Fact]
    public async Task List_ReturnsReportsNewestFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 9, 30), new DateTimeOffset(2026, 11, 7, 8, 0, 0, TimeSpan.Zero), ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 11, 5, 12, 30, 15, TimeSpan.Zero), ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 11, 6, 8, 0, 0, TimeSpan.Zero), ct);
        await using var api = CreateApi(bucket);

        var reports = await ListAsync(api, "analyst", ct);

        // By month first: a report of September sent again in November stays below October's.
        Assert.Equal(
            [("2026-10", "20261106080000.xml"), ("2026-10", "20261105123015.xml"), ("2026-09", "20261107080000.xml")],
            reports.Select(report => (report.ReferenceMonth, report.FileName)));
        Assert.Equal(new DateTimeOffset(2026, 11, 5, 12, 30, 15, TimeSpan.Zero), reports[1].GeneratedAt);
        Assert.All(reports, report => Assert.Equal(Content.Length, report.Size));
    }

    [Fact]
    public async Task List_ReadsSha256FromMetadata()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero), ct);
        await PutAsync(s3, bucket, "credit-position/2026-09/20261005080000.xml", ct);
        await using var api = CreateApi(bucket);

        var reports = await ListAsync(api, "analyst", ct);

        Assert.Equal([Convert.ToHexStringLower(SHA256.HashData(Content)), null], reports.Select(report => report.Sha256));
    }

    [Fact]
    public async Task List_WithoutReports_Returns200Empty()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        await using var api = CreateApi(await CreateBucketAsync(s3, ct));

        Assert.Empty(await ListAsync(api, "analyst", ct));
    }

    // Nobody stops an operator from putting something else in the bucket. It has no address to download from.
    [Fact]
    public async Task List_IgnoresObjectsThatAreNotReports()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        string[] keys =
        [
            "credit-position/2026-10/",
            "credit-position/2026-10/20261105080000.xml.bak",
            "credit-position/2026-10/20261399999999.xml",
            "credit-position/2026-10/old/20261105080000.xml",
            "credit-position/leia-me.txt",
            "other/2026-10/20261105080000.xml",
        ];
        foreach (var key in keys)
        {
            await PutAsync(s3, bucket, key, ct);
        }

        await using var api = CreateApi(bucket);

        Assert.Empty(await ListAsync(api, "analyst", ct));
    }

    // S3 lists at most 1,000 keys at a time.
    [Fact]
    public async Task List_ReadsEveryPageOfTheBucket()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        var first = new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
        await Parallel.ForAsync(0, 1001, ct, async (second, token) =>
            await PutAsync(s3, bucket, $"credit-position/2026-10/{first.AddSeconds(second):yyyyMMddHHmmss}.xml", token));
        await using var api = CreateApi(bucket);

        Assert.Equal(1001, (await ListAsync(api, "analyst", ct)).Count);
    }

    [Fact]
    public async Task Download_AsSupervisor_ReturnsSameBytesAndSha256()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero), ct);
        await using var api = CreateApi(bucket);
        var listed = Assert.Single(await ListAsync(api, "supervisor", ct));

        var response = await ClientFor(api, "supervisor").GetAsync($"/reports/{listed.ReferenceMonth}/{listed.FileName}", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("credit-position-2026-10-20261105080000.xml", response.Content.Headers.ContentDisposition?.FileName);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        Assert.Equal(Content, bytes);
        Assert.Equal(listed.Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    // The file has the customers' full CPF.
    [Theory]
    [InlineData("analyst")]
    [InlineData("operator")]
    [InlineData("reporting")]
    public async Task Download_AsAnyOtherRole_Returns403(string role)
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var bucket = await CreateBucketAsync(s3, ct);
        await UploadAsync(s3, bucket, new DateOnly(2026, 10, 31), new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero), ct);
        await using var api = CreateApi(bucket);

        var response = await ClientFor(api, role).GetAsync("/reports/2026-10/20261105080000.xml", ct);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden", ct);
    }

    [Fact]
    public async Task Download_Unknown_Returns404WithCode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        await using var api = CreateApi(await CreateBucketAsync(s3, ct));

        var response = await ClientFor(api, "supervisor").GetAsync("/reports/2026-10/20261105080000.xml", ct);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "report.not_found", ct);
    }

    // A wrong setting is not a missing report.
    [Fact]
    public async Task Download_WithoutTheBucket_Returns500()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = CreateApi("bucket-that-does-not-exist");

        var response = await ClientFor(api, "supervisor").GetAsync("/reports/2026-10/20261105080000.xml", ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Theory]
    [InlineData("/reports/2026-10/leia-me.txt")]
    [InlineData("/reports/2026-10/2026110508000.xml")]
    [InlineData("/reports/2026-10/..%2F2026-09%2F20261105080000.xml")]
    [InlineData("/reports/2026/20261105080000.xml")]
    public async Task Download_InvalidName_Returns404(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        await using var api = CreateApi(await CreateBucketAsync(s3, ct));

        var response = await ClientFor(api, "supervisor").GetAsync(path, ct);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "request.route_not_found", ct);
    }

    // The settings and the credentials come the way they do in the compose, so the API builds its own client.
    private WebApplicationFactory<GrantLoanRequest> CreateApi(string bucket)
    {
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");

        return new ReportApiFactory("Server=unused").WithWebHostBuilder(builder => builder
            .UseSetting("S3:ServiceUrl", floci.ServiceUrl)
            .UseSetting("S3:ForcePathStyle", "true")
            .UseSetting("S3:BucketName", bucket));
    }

    private static HttpClient ClientFor(WebApplicationFactory<GrantLoanRequest> api, string role) =>
        api.CreateClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, [role]));

    private static async Task<List<Report>> ListAsync(
        WebApplicationFactory<GrantLoanRequest> api, string role, CancellationToken ct) =>
        (await ClientFor(api, role).GetFromJsonAsync<List<Report>>("/reports", ct))!;

    private static async Task<string> CreateBucketAsync(AmazonS3Client s3, CancellationToken ct)
    {
        var bucket = $"reports-{Guid.NewGuid():N}";
        await s3.PutBucketAsync(bucket, ct);

        return bucket;
    }

    private static Task UploadAsync(
        IAmazonS3 s3, string bucket, DateOnly referenceDate, DateTimeOffset generatedAt, CancellationToken ct) =>
        new S3ReportStore(s3, Options.Create(new S3Options { BucketName = bucket }))
            .UploadAsync(referenceDate, Content, generatedAt, ct);

    // Not through the worker: without the metadata, and with any key.
    private static Task PutAsync(AmazonS3Client s3, string bucket, string key, CancellationToken ct) =>
        s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, ContentBody = "x" }, ct);

    private static async Task AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.NotEmpty(problem.GetProperty("traceId").GetString()!);
    }

    private sealed record Report(string ReferenceMonth, string FileName, DateTimeOffset GeneratedAt, long Size, string? Sha256);
}
