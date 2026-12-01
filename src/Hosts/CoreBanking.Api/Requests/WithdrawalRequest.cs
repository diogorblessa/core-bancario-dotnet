namespace CoreBanking.Api.Requests;

public sealed record WithdrawalRequest(
    Guid AccountId,
    decimal Amount,
    DateOnly? BookingDate,
    string? ExternalReference,
    string? Description);
