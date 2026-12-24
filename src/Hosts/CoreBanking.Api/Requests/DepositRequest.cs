namespace CoreBanking.Api.Requests;

// In every request, the fields with a default are the ones the client may leave out. The OpenAPI document lists the
// others as required.
public sealed record DepositRequest(
    Guid AccountId,
    decimal Amount,
    string? ExternalReference,
    DateOnly? BookingDate = null,
    string? Description = null);
