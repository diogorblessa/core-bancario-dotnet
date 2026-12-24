using System.Security.Cryptography;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CoreBanking.Testing.Auth;

// Access tokens with the same claims as Keycloak's, signed by a key created in this process: no test needs Keycloak.
// The audiences and roles are written out, not taken from the hosts' constants: they are the contract with the realm
// file (keycloak/core-banking-realm.json), so renaming one only in the code fails the tests.
public static class TestTokens
{
    public const string Issuer = "https://issuer.test/realms/core-banking";

    public const string LedgerAudience = "core-banking-api";

    public const string ReconciliationAudience = "reconciliation-service";

    public static readonly string[] AllRoles = ["analyst", "supervisor", "operator", "reporting"];

    internal static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    // A negative lifetime gives a token that has already expired. The API still accepts one for 5 minutes, the default
    // clock tolerance of the token validation.
    public static string Create(
        string audience,
        IEnumerable<string> roles,
        string subject = "test-user",
        string clientId = "test-client",
        TimeSpan? lifetime = null)
    {
        var expires = DateTime.UtcNow + (lifetime ?? TimeSpan.FromHours(1));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            NotBefore = expires.AddHours(-1),
            Expires = expires,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = subject,
                ["azp"] = clientId,
                ["roles"] = roles.ToArray(),
            },
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
