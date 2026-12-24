namespace CoreBanking.Api.Requests;

public sealed record TransferRequest(
    Guid FromAccountId,
    Guid ToAccountId,
    decimal Amount,
    DateOnly? BookingDate = null,
    string? Description = null);
