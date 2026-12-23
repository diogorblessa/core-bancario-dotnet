using CoreBanking.Credit.Domain;

namespace CoreBanking.Credit.Application.Loans;

// The same limits and codes as the ledger's paged queries, which this module cannot reference.
internal static class Paging
{
    private const int MaxPageSize = 200;

    public static void EnsureValid(int page, int pageSize)
    {
        if (page < 1)
        {
            throw new CreditException("query.invalid_page", "Page must be 1 or greater.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new CreditException("query.invalid_page_size", $"Page size must be between 1 and {MaxPageSize}.");
        }

        // (page - 1) * pageSize must fit in an int.
        if (page - 1 > int.MaxValue / pageSize)
        {
            throw new CreditException("query.invalid_page", "Page is beyond the last possible page.");
        }
    }
}
