namespace CoreBanking.RegulatoryReporting.Worker.Api;

public sealed class CoreBankingApiOptions
{
    public const string Section = "CoreBankingApi";

    // Absolute http or https URL of the API: http://localhost:8080 on the machine, http://api:8080 in the compose.
    public Uri? BaseUrl { get; set; }
}
