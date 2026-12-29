namespace CoreBanking.Api.Reports;

// The same section and names as the regulatory worker, which writes the files this API reads.
public sealed class ReportStorageOptions
{
    public const string Section = "S3";

    // Set only for an emulator (Floci). Empty: the SDK resolves the real AWS endpoint from the region.
    public Uri? ServiceUrl { get; set; }

    // http://host/bucket/key instead of http://bucket.host/key. Emulators need it: they have no DNS per bucket.
    public bool ForcePathStyle { get; set; }

    public string BucketName { get; set; } = string.Empty;
}
