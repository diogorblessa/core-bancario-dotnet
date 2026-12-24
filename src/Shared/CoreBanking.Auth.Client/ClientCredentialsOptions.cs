namespace CoreBanking.Auth.Client;

// The machine's own identity in Keycloak: a confidential client, with a secret and no user.
public sealed class ClientCredentialsOptions
{
    // Absolute http or https URL: http://localhost:8180/... on the machine, http://keycloak:8080/... in the compose.
    public Uri? TokenEndpoint { get; set; }

    public string ClientId { get; set; } = "";

    public string ClientSecret { get; set; } = "";
}
