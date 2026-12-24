using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace CoreBanking.Auth.Client;

// Puts the machine's access token in every request (OAuth 2.0 client credentials): the client sends its id and secret
// to Keycloak, receives a token and reuses it until shortly before it expires.
public sealed class ClientCredentialsHandler(ClientCredentialsOptions options, HttpMessageInvoker tokenClient, TimeProvider time)
    : DelegatingHandler
{
    // A token about to expire could expire on the way to the API.
    private static readonly TimeSpan RenewBefore = TimeSpan.FromSeconds(60);

    // One token request at a time: the others wait for it and use the same token.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private string? _token;

    private DateTimeOffset _renewAt;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync(cancellationToken));

        return await base.SendAsync(request, cancellationToken);
    }

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is null || time.GetUtcNow() >= _renewAt)
            {
                // Counted from before the request, so the time on the network does not extend the token.
                var requestedAt = time.GetUtcNow();
                var response = await RequestTokenAsync(ct);
                _token = response.AccessToken;
                _renewAt = requestedAt.AddSeconds(response.ExpiresIn) - RenewBefore;
            }

            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<TokenResponse> RequestTokenAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, options.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret,
            }),
        };
        using var response = await tokenClient.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode)
        {
            // The body says why ("invalid_client", for example). It never repeats the secret.
            throw new HttpRequestException(
                $"No token for client {options.ClientId}: {options.TokenEndpoint} answered {(int)response.StatusCode} "
                + await response.Content.ReadAsStringAsync(ct),
                inner: null,
                response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
            ?? throw new HttpRequestException($"Empty body from {options.TokenEndpoint}.");
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
