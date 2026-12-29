using System.Globalization;
using System.Text.RegularExpressions;

using Amazon.S3;
using Amazon.S3.Model;

using Microsoft.Extensions.Options;

namespace CoreBanking.Api.Reports;

// The files the regulatory worker stores, one per run: credit-position/{yyyy-MM}/{yyyyMMddHHmmss}.xml. The month and
// the time, in UTC, come from the key, and the hash from the object's metadata.
public sealed partial class S3ReportReader(IAmazonS3 s3, IOptions<ReportStorageOptions> options)
{
    private const string Prefix = "credit-position/";

    // By month and then by time, both newest first, which is the order of the keys from last to first.
    public async Task<IReadOnlyList<ReportView>> ListAsync(CancellationToken ct)
    {
        var request = new ListObjectsV2Request { BucketName = options.Value.BucketName, Prefix = Prefix };
        var reports = new List<(string Key, ReportView View)>();
        await foreach (var stored in s3.Paginators.ListObjectsV2(request).S3Objects.WithCancellation(ct))
        {
            if (Parse(stored) is { } view)
            {
                reports.Add((stored.Key, view));
            }
        }

        // The listing does not bring the metadata: one more request per file, a few at a time.
        var views = new ReportView[reports.Count];
        await Parallel.ForAsync(0, reports.Count, new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = ct },
            async (index, token) =>
            {
                var (key, view) = reports[index];
                var metadata = await s3.GetObjectMetadataAsync(options.Value.BucketName, key, token);
                views[^(index + 1)] = view with { Sha256 = metadata.Metadata["sha256"] };
            });

        return views;
    }

    // Null when there is no such file. The caller disposes the response, which holds the connection to S3.
    public async Task<GetObjectResponse?> OpenAsync(string referenceMonth, string fileName, CancellationToken ct)
    {
        try
        {
            return await s3.GetObjectAsync(options.Value.BucketName, $"{Prefix}{referenceMonth}/{fileName}", ct);
        }
        catch (NoSuchKeyException)
        {
            return null;
        }
    }

    // Null for anything else someone put under the prefix.
    private static ReportView? Parse(S3Object stored)
    {
        var match = ReportKey().Match(stored.Key);
        if (!match.Success
            || !DateTimeOffset.TryParseExact(match.Groups["time"].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var generatedAt))
        {
            return null;
        }

        return new ReportView(match.Groups["month"].Value, $"{match.Groups["time"].Value}.xml", generatedAt, stored.Size ?? 0, null);
    }

    [GeneratedRegex(@"^credit-position/(?<month>[0-9]{4}-[0-9]{2})/(?<time>[0-9]{14})\.xml\z")]
    private static partial Regex ReportKey();
}
