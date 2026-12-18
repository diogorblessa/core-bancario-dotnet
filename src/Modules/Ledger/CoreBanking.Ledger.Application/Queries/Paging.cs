using CoreBanking.Ledger.Domain;

namespace CoreBanking.Ledger.Application.Queries;

// Shared by the paged queries: the repositories skip (page - 1) * pageSize rows.
public static class Paging
{
    private const int MaxPageSize = 200;

    public static void EnsureValid(int page, int pageSize)
    {
        if (page < 1)
        {
            throw new DomainException("query.invalid_page", "Page must be 1 or greater.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new DomainException("query.invalid_page_size", $"Page size must be between 1 and {MaxPageSize}.");
        }

        // (page - 1) * pageSize must fit in an int.
        if (page - 1 > int.MaxValue / pageSize)
        {
            throw new DomainException("query.invalid_page", "Page is beyond the last possible page.");
        }
    }
}
