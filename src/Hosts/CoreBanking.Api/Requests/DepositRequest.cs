namespace CoreBanking.Api.Requests;

public sealed record DepositRequest(
    Guid AccountId,
    decimal Amount,
    DateOnly? BookingDate,
    string? ExternalReference,
    string? Description);
