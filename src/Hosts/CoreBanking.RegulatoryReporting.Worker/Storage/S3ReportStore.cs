using System.Globalization;
using System.Security.Cryptography;

using Amazon.S3;
using Amazon.S3.Model;

using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Worker.Storage;

// Reports in an S3 bucket, one object per run: credit-position/{yyyy-MM}/{yyyyMMddHHmmss}.xml. The month is a key
// prefix (S3 has no folders) and the timestamp, in UTC, keeps every run.
public sealed class S3ReportStore(IAmazonS3 s3, IOptions<S3Options> options) : IReportStore
{
    public async Task<string> UploadAsync(DateOnly referenceDate, byte[] content, DateTimeOffset generatedAt, CancellationToken ct)
    {
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{Prefix(referenceDate)}{generatedAt.UtcDateTime:yyyyMMddHHmmss}.xml");

        using var body = new MemoryStream(content);
        var request = new PutObjectRequest
        {
            BucketName = options.Value.BucketName,
            Key = key,
            InputStream = body,
            // With the right type, a browser opening a presigned URL shows the XML instead of downloading it.
            ContentType = "application/xml",
            // Conditional write: if the key already exists, S3 answers 412 and keeps the object that was there.
            // Without it, a PUT on an existing key replaces the object silently.
            IfNoneMatch = "*",
        };
        // Sent as x-amz-meta-* headers. S3 stores them as given; the hash lets anyone who downloads the file check
        // that it is the one the bank sent.
        request.Metadata.Add("reference-date", referenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        request.Metadata.Add("sha256", Convert.ToHexStringLower(SHA256.HashData(content)));

        await s3.PutObjectAsync(request, ct);

        return key;
    }

    // One key under the month's prefix is enough to answer.
    public async Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct)
    {
        var response = await s3.ListObjectsV2Async(
            new ListObjectsV2Request { BucketName = options.Value.BucketName, Prefix = Prefix(referenceDate), MaxKeys = 1 }, ct);

        return response.KeyCount > 0;
    }

    private static string Prefix(DateOnly referenceDate) =>
        string.Create(CultureInfo.InvariantCulture, $"credit-position/{referenceDate:yyyy-MM}/");
}
