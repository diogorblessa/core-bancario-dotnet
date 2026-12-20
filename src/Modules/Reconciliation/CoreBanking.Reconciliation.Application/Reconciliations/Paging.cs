using CoreBanking.Reconciliation.Domain;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

// Same rules and codes as the ledger's paged queries: the repository skips (page - 1) * pageSize results.
public static class Paging
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    public static void EnsureValid(int page, int pageSize)
    {
        if (page < 1)
        {
            throw new ReconciliationException("query.invalid_page", "Page must be 1 or greater.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            throw new ReconciliationException("query.invalid_page_size", $"Page size must be between 1 and {MaxPageSize}.");
        }

        // (page - 1) * pageSize must fit in an int.
        if (page - 1 > int.MaxValue / pageSize)
        {
            throw new ReconciliationException("query.invalid_page", "Page is beyond the last possible page.");
        }
    }
}
