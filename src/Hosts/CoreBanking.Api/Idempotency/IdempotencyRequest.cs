namespace CoreBanking.Api.Idempotency;

// Set on the request by IdempotencyFilter and read by HandlerRunner. RequestHash is SHA-256 in hexadecimal.
public sealed record IdempotencyRequest(string Key, string RequestHash);
