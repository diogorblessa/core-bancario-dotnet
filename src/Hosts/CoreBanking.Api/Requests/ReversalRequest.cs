namespace CoreBanking.Api.Requests;

// The whole body is optional: without it, the reversal is booked today.
public sealed record ReversalRequest(DateOnly? BookingDate = null);
