using System.Globalization;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// The checks the XSD cannot make: the file can be well formed and still disagree with the books. Every check runs,
// so one run shows every problem. Messages name the customer by id, never by CPF: they go to the log.
public static class ReportValidator
{
    public static IReadOnlyList<ValidationError> Validate(ReportInput input)
    {
        var errors = new List<ValidationError>();

        if (!input.PeriodClosed)
        {
            errors.Add(new ValidationError("period.not_closed",
                $"Period {input.ReferenceDate:yyyy-MM} is not closed: its balances can still change."));
        }

        if (input.Positions.Count == 0)
        {
            errors.Add(new ValidationError("report.empty", "No customer has an outstanding balance on the reference date."));
        }

        // Subsidiary ledger (the contracts) against the general ledger (account 1.6.1): exact, to the cent.
        var positionsTotal = input.Positions.Sum(position => position.Total);

        if (positionsTotal != input.LedgerBalance)
        {
            errors.Add(new ValidationError("position.ledger_mismatch", string.Create(CultureInfo.InvariantCulture,
                $"Positions total {positionsTotal:0.00}, but the ledger balance of account 1.6.1 is {input.LedgerBalance:0.00}.")));
        }

        foreach (var position in input.Positions)
        {
            if (!CpfRules.IsValid(position.Document))
            {
                errors.Add(new ValidationError("customer.invalid_document",
                    $"Customer {position.CustomerId} has an invalid document."));
            }

            if (position.Total < 0 || position.DueUpTo90Days < 0 || position.DueOver90Days < 0 || position.Overdue < 0)
            {
                errors.Add(new ValidationError("position.negative_amount",
                    $"Customer {position.CustomerId} has a negative amount."));
            }
        }

        return errors;
    }
}
