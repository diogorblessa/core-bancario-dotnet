namespace CoreBanking.Api.Requests;

// Nullable because the JSON may leave a field out; the endpoint and the domain reject the missing values.
public sealed record CreateCustomerRequest(string? Name, string? Document);
