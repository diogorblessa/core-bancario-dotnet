namespace CoreBanking.Credit.Domain.Loans;

public sealed class LoanContract
{
    // Largest amount a decimal(19,2) column stores, the same limit as the ledger's.
    public const decimal MaxAmount = 99_999_999_999_999_999.99m;

    // 35 years of monthly installments. Without a limit, one request with hundreds of thousands of installments
    // fills the API's memory and the database.
    public const int MaxInstallments = 420;

    private readonly List<Installment> _installments = [];

    public Guid Id { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerAccountCode { get; private set; } = string.Empty;

    public decimal Principal { get; private set; }

    public DateOnly RequestedGrantDate { get; private set; }

    // Date sent to the ledger. It differs from the requested date only after RedateGrant.
    public DateOnly GrantPostingDate { get; private set; }

    // Date the ledger confirmed. Null until then.
    public DateOnly? GrantDate { get; private set; }

    public LoanStatus Status { get; private set; }

    // The ledger's error code when it refused the grant, so a repeat of the request gets the same answer.
    public string? RejectionCode { get; private set; }

    public string RequestKey { get; private set; } = string.Empty;

    public string RequestHash { get; private set; } = string.Empty;

    public IReadOnlyList<Installment> Installments => _installments;

    // Used by EF Core to materialize contracts from the database.
    private LoanContract()
    {
    }

    public static LoanContract Create(
        Guid customerId,
        string customerAccountCode,
        decimal principal,
        DateOnly grantDate,
        IReadOnlyList<ScheduledInstallment> schedule,
        string requestKey,
        string requestHash)
    {
        if (!IsValidAmount(principal) || schedule.Any(s => !IsValidAmount(s.Amount)))
        {
            throw new CreditException(
                "loan.invalid_amount",
                $"Amounts must be positive, have at most 2 decimal places and be at most {MaxAmount}.");
        }

        if (schedule.Count == 0)
        {
            throw new CreditException("loan.invalid_schedule", "A loan needs at least one installment.");
        }

        if (schedule.Count > MaxInstallments)
        {
            throw new CreditException(
                "loan.invalid_schedule", $"A loan has at most {MaxInstallments} installments.");
        }

        var previousDate = grantDate;

        foreach (var dueDate in schedule.Select(s => s.DueDate))
        {
            if (dueDate <= previousDate)
            {
                throw new CreditException(
                    "loan.invalid_schedule", "Due dates must be after the grant date and in increasing order.");
            }

            previousDate = dueDate;
        }

        if (schedule.Sum(s => s.Amount) != principal)
        {
            throw new CreditException("loan.schedule_mismatch", "Installments must add up to the principal.");
        }

        var contract = new LoanContract
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            CustomerAccountCode = customerAccountCode,
            Principal = principal,
            RequestedGrantDate = grantDate,
            GrantPostingDate = grantDate,
            Status = LoanStatus.PendingGrant,
            RequestKey = requestKey,
            RequestHash = requestHash,
        };

        contract._installments.AddRange(schedule.Select((s, index) => new Installment(index + 1, s.DueDate, s.Amount)));

        return contract;
    }

    public void ConfirmGrant(DateOnly bookingDate)
    {
        EnsurePendingGrant();
        GrantDate = bookingDate;
        Status = LoanStatus.Active;
    }

    public void RejectGrant(string code)
    {
        EnsurePendingGrant();
        Status = LoanStatus.Rejected;
        RejectionCode = code;
    }

    public void RedateGrant(DateOnly newDate)
    {
        EnsurePendingGrant();
        GrantPostingDate = newDate;
    }

    public Installment StartPayment(int number, decimal amount, DateOnly paymentDate)
    {
        // Before the contract status: paying the last installment again finds a settled contract.
        if (_installments.Any(i => i.Number == number && i.Status == InstallmentStatus.Paid))
        {
            throw new CreditException("loan.installment_already_paid", $"Installment {number} is already paid.");
        }

        if (Status != LoanStatus.Active)
        {
            throw new CreditException("loan.not_active", "Only an active loan accepts payments.");
        }

        if (_installments.Any(i => i.Status == InstallmentStatus.PendingPosting))
        {
            throw new CreditException("loan.payment_pending", "Another payment is waiting for the ledger.");
        }

        // An active contract always has an open installment: paying the last one settles it.
        var next = _installments.OrderBy(i => i.Number).First(i => i.Status == InstallmentStatus.Open);

        if (number != next.Number)
        {
            throw new CreditException(
                "loan.installment_out_of_order", $"The next installment to pay is number {next.Number}.");
        }

        if (amount != next.Amount)
        {
            throw new CreditException(
                "loan.partial_payment_not_supported", "The payment must be the exact installment amount.");
        }

        if (paymentDate < GrantDate)
        {
            throw new CreditException("loan.payment_before_grant", $"The loan was granted on {GrantDate:yyyy-MM-dd}.");
        }

        next.StartPayment(paymentDate);

        return next;
    }

    public void ConfirmPayment(int number, DateOnly bookingDate)
    {
        PendingPayment(number).ConfirmPayment(bookingDate);

        if (_installments.All(i => i.Status == InstallmentStatus.Paid))
        {
            Status = LoanStatus.Settled;
        }
    }

    public void CancelPayment(int number) => PendingPayment(number).CancelPayment();

    public void RedatePayment(int number, DateOnly newDate) => PendingPayment(number).RedatePayment(newDate);

    // The installments add up to the principal, so the unpaid ones are principal minus payments up to asOf.
    public decimal OutstandingAt(DateOnly asOf) => UnpaidAt(asOf).Sum(i => i.Amount);

    public LoanAging AgingAt(DateOnly asOf)
    {
        decimal dueUpTo90Days = 0m, dueOver90Days = 0m, overdue = 0m;

        foreach (var installment in UnpaidAt(asOf))
        {
            var daysUntilDue = installment.DueDate.DayNumber - asOf.DayNumber;

            if (daysUntilDue < 0)
            {
                overdue += installment.Amount;
            }
            else if (daysUntilDue <= 90)
            {
                dueUpTo90Days += installment.Amount;
            }
            else
            {
                dueOver90Days += installment.Amount;
            }
        }

        return new LoanAging(dueUpTo90Days, dueOver90Days, overdue);
    }

    // Only what the ledger confirmed counts, on the date it confirmed.
    private IEnumerable<Installment> UnpaidAt(DateOnly asOf) =>
        GrantDate is null || GrantDate > asOf ? [] : _installments.Where(i => i.IsUnpaidAt(asOf));

    private void EnsurePendingGrant()
    {
        if (Status != LoanStatus.PendingGrant)
        {
            throw new CreditException("loan.not_pending_grant", "The grant is not waiting for the ledger.");
        }
    }

    private Installment PendingPayment(int number) =>
        _installments.FirstOrDefault(i => i.Number == number && i.Status == InstallmentStatus.PendingPosting)
        ?? throw new CreditException(
            "loan.payment_not_pending", $"Installment {number} has no payment waiting for the ledger.");

    private static bool IsValidAmount(decimal amount) =>
        amount > 0m && amount <= MaxAmount && decimal.Round(amount, 2) == amount;
}
