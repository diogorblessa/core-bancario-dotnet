namespace CoreBanking.Hosting.Auth;

// Routes name what they need, and AddCoreBankingAuth says which role has it.
public static class CoreBankingPolicies
{
    // Any of the four roles. Also the fallback: a route that declares nothing still needs it.
    public const string Read = "Read";

    public const string Write = "Write";

    public const string ClosePeriod = "ClosePeriod";

    // The full CPF of the customers, in GET /loans.
    public const string ReadCustomerDocuments = "ReadCustomerDocuments";

    public const string DownloadReports = "DownloadReports";
}
