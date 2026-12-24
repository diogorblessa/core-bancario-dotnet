namespace CoreBanking.Hosting.Auth;

// The realm roles of keycloak/core-banking-realm.json. They arrive in the token's "roles" claim.
public static class CoreBankingRoles
{
    public const string Analyst = "analyst";

    public const string Supervisor = "supervisor";

    public const string Operator = "operator";

    public const string Reporting = "reporting";
}
