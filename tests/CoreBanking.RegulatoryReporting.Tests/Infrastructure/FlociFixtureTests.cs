using System.Text;

using Amazon.S3.Model;

namespace CoreBanking.RegulatoryReporting.Tests.Infrastructure;

public sealed class FlociFixtureTests(FlociFixture floci) : IClassFixture<FlociFixture>
{
    [Fact]
    public async Task Fixture_BucketExists_AndAcceptsPutAndGet()
    {
        var ct = TestContext.Current.CancellationToken;
        using var s3 = floci.CreateClient();
        var put = new PutObjectRequest
        {
            BucketName = FlociFixture.BucketName,
            Key = "fixture-test/hello.txt",
            ContentBody = "hello",
        };
        put.Metadata.Add("reference-date", "2026-10-31");

        await s3.PutObjectAsync(put, ct);
        using var get = await s3.GetObjectAsync(FlociFixture.BucketName, "fixture-test/hello.txt", ct);
        using var reader = new StreamReader(get.ResponseStream, Encoding.UTF8);

        Assert.Equal("hello", await reader.ReadToEndAsync(ct));
        Assert.Equal("2026-10-31", get.Metadata["reference-date"]);
    }
}
