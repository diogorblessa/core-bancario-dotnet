using System.Net;
using System.Text;

using Amazon.S3;

using CoreBanking.RegulatoryReporting.Tests.Infrastructure;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Tests.Storage;

// Against a real Floci. Each test uses its own month, so they do not see each other's objects.
public sealed class S3ReportStoreTests(FlociFixture floci) : IClassFixture<FlociFixture>
{
    private static readonly TimeSpan SaoPaulo = TimeSpan.FromHours(-3);

    [Fact]
    public async Task Upload_StoresObjectWithExpectedKeyAndMetadata()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var store = CreateStore(s3);
        var generatedAt = new DateTimeOffset(2026, 11, 5, 9, 30, 15, SaoPaulo);

        var key = await store.UploadAsync(new DateOnly(2026, 10, 31), Encoding.UTF8.GetBytes("<report>ok</report>"), generatedAt, ct);

        // The timestamp is in UTC: 09:30:15 in São Paulo is 12:30:15 UTC.
        Assert.Equal("credit-position/2026-10/20261105123015.xml", key);
        using var stored = await s3.GetObjectAsync(FlociFixture.BucketName, key, ct);
        using var reader = new StreamReader(stored.ResponseStream, Encoding.UTF8);
        Assert.Equal("<report>ok</report>", await reader.ReadToEndAsync(ct));
        Assert.Equal("application/xml", stored.Headers.ContentType);
        Assert.Equal("2026-10-31", stored.Metadata["reference-date"]);
        Assert.Equal("23eb94befbe23d63e104aea0854548e41f458f7bee8a072081d35359fdc7f231", stored.Metadata["sha256"]);
    }

    [Fact]
    public async Task SecondRunSameDate_CreatesNewObject()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var store = CreateStore(s3);
        var referenceDate = new DateOnly(2026, 9, 30);

        var first = await store.UploadAsync(referenceDate, Encoding.UTF8.GetBytes("<report>ok</report>"),
            new DateTimeOffset(2026, 10, 2, 8, 0, 0, SaoPaulo), ct);
        var second = await store.UploadAsync(referenceDate, Encoding.UTF8.GetBytes("<report>second</report>"),
            new DateTimeOffset(2026, 10, 2, 8, 0, 1, SaoPaulo), ct);

        Assert.NotEqual(first, second);
        Assert.Equal("<report>ok</report>", await ReadAsync(s3, first, ct));
        Assert.Equal("<report>second</report>", await ReadAsync(s3, second, ct));
    }

    // Two runs in the same second get the same key: the second upload is refused and the first file stays.
    [Fact]
    public async Task SameKey_IsRefused_AndKeepsTheFirstObject()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var store = CreateStore(s3);
        var referenceDate = new DateOnly(2026, 8, 31);
        var generatedAt = new DateTimeOffset(2026, 9, 1, 8, 0, 0, SaoPaulo);

        var key = await store.UploadAsync(referenceDate, Encoding.UTF8.GetBytes("<report>ok</report>"), generatedAt, ct);
        var refused = await Assert.ThrowsAsync<AmazonS3Exception>(() =>
            store.UploadAsync(referenceDate, Encoding.UTF8.GetBytes("<report>second</report>"), generatedAt, ct));

        Assert.Equal(HttpStatusCode.PreconditionFailed, refused.StatusCode);
        Assert.Equal("<report>ok</report>", await ReadAsync(s3, key, ct));
    }

    [Fact]
    public async Task ExistsForPeriod_TrueAfterUpload()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var store = CreateStore(s3);
        var referenceDate = new DateOnly(2026, 7, 31);

        Assert.False(await store.ExistsForPeriodAsync(referenceDate, ct));

        await store.UploadAsync(referenceDate, Encoding.UTF8.GetBytes("<report>ok</report>"),
            new DateTimeOffset(2026, 8, 3, 8, 0, 0, SaoPaulo), ct);

        Assert.True(await store.ExistsForPeriodAsync(referenceDate, ct));
        Assert.False(await store.ExistsForPeriodAsync(new DateOnly(2026, 6, 30), ct));
    }

    private static S3ReportStore CreateStore(IAmazonS3 s3) =>
        new(s3, Options.Create(new S3Options { BucketName = FlociFixture.BucketName }));

    private static async Task<string> ReadAsync(IAmazonS3 s3, string key, CancellationToken ct)
    {
        using var stored = await s3.GetObjectAsync(FlociFixture.BucketName, key, ct);
        using var reader = new StreamReader(stored.ResponseStream, Encoding.UTF8);

        return await reader.ReadToEndAsync(ct);
    }
}
