namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// The report's subsidiary ledger: one position per customer on the reference date. Pure, so it is tested
// without the API. GET /loans already filters by date and settlement; the filter here keeps the report right
// even if that ever changes.
public static class CreditPositionCalculator
{
    public static IReadOnlyList<CustomerCreditPosition> Calculate(DateOnly referenceDate, IReadOnlyList<LoanSnapshot> loans) =>
        [.. loans
            .Where(loan => loan.GrantDate <= referenceDate && loan.Outstanding != 0)
            .GroupBy(loan => loan.CustomerId)
            .Select(group =>
            {
                // Name and document come from the customer, so every contract in the group carries the same ones.
                var first = group.First();

                return new CustomerCreditPosition(
                    group.Key,
                    first.CustomerName,
                    first.CustomerDocument,
                    group.Sum(loan => loan.Outstanding),
                    group.Sum(loan => loan.DueUpTo90Days),
                    group.Sum(loan => loan.DueOver90Days),
                    group.Sum(loan => loan.Overdue),
                    [.. group]);
            })
            .OrderBy(position => position.Document, StringComparer.Ordinal)];
}
