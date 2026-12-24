namespace CoreBanking.Api.Requests;

public sealed record WithdrawalRequest(
    Guid AccountId,
    decimal Amount,
    string? ExternalReference,
    DateOnly? BookingDate = null,
    string? Description = null);
