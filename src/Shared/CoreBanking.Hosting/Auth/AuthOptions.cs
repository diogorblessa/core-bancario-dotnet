namespace CoreBanking.Hosting.Auth;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    // The issuer: the only accepted "iss", exactly as Keycloak writes it in the tokens.
    public string Authority { get; set; } = "";

    // Where to download the issuer's metadata and keys, when the host reaches Keycloak by another address (the compose
    // network). Without it, under the Authority.
    public string? MetadataAddress { get; set; }

    // This host's name in the token's "aud": a token for the other host is refused.
    public string Audience { get; set; } = "";

    // False only where Keycloak runs without TLS: the compose and Development.
    public bool RequireHttpsMetadata { get; set; } = true;
}
