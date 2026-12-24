using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CoreBanking.Hosting.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddCoreBankingAuth(this IServiceCollection services, IConfiguration configuration)
    {
        // A wrong setting stops the process at startup, not at the first request.
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.Section))
            .Validate(
                options => Uri.TryCreate(options.Authority, UriKind.Absolute, out _),
                $"{AuthOptions.Section}:{nameof(AuthOptions.Authority)} must be the absolute URL of the issuer.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Audience),
                $"{AuthOptions.Section}:{nameof(AuthOptions.Audience)} is required.")
            .Validate(
                options => !options.RequireHttpsMetadata
                    || (options.MetadataAddress ?? options.Authority).StartsWith("https://", StringComparison.OrdinalIgnoreCase),
                $"The issuer's metadata needs https, unless {AuthOptions.Section}:{nameof(AuthOptions.RequireHttpsMetadata)} is false.")
            .ValidateOnStart();

        // JwtBearer downloads the issuer's keys on the first token and checks the signature, "iss", "aud" and "exp".
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, authOptions) =>
            {
                var auth = authOptions.Value;
                jwt.Authority = auth.Authority;
                jwt.Audience = auth.Audience;
                jwt.RequireHttpsMetadata = auth.RequireHttpsMetadata;

                if (auth.MetadataAddress is not null)
                {
                    jwt.MetadataAddress = auth.MetadataAddress;
                }

                // Keep the claim names of the token. By default "sub" and others get long XML names.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters.ValidIssuer = auth.Authority;
                jwt.TokenValidationParameters.NameClaimType = "preferred_username";
                jwt.TokenValidationParameters.RoleClaimType = "roles";
            });

        var read = new AuthorizationPolicyBuilder()
            .RequireRole(
                CoreBankingRoles.Analyst, CoreBankingRoles.Supervisor, CoreBankingRoles.Operator, CoreBankingRoles.Reporting)
            .Build();
        services.AddAuthorizationBuilder()
            .AddPolicy(CoreBankingPolicies.Read, read)
            .AddPolicy(CoreBankingPolicies.Write, policy => policy.RequireRole(CoreBankingRoles.Operator))
            .AddPolicy(CoreBankingPolicies.ClosePeriod, policy => policy.RequireRole(CoreBankingRoles.Supervisor))
            .AddPolicy(CoreBankingPolicies.ReadCustomerDocuments, policy => policy.RequireRole(CoreBankingRoles.Reporting))
            .AddPolicy(CoreBankingPolicies.DownloadReports, policy => policy.RequireRole(CoreBankingRoles.Supervisor))
            // A new route is closed by default, even if nobody remembers to protect it.
            .SetFallbackPolicy(read);

        return services;
    }
}
