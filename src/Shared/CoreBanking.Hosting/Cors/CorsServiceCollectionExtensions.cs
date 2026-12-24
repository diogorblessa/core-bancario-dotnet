using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Hosting.Cors;

public static class CorsServiceCollectionExtensions
{
    // Lets the frontend's page, served from another origin, call the API. Without Cors:AllowedOrigins no other origin
    // can. This protects the user of the browser, not the API: curl ignores it, and what guards the API is the token.
    public static IServiceCollection AddCoreBankingCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        // No AllowCredentials: the token goes in a header, and the APIs have no cookie.
        return services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .WithOrigins(origins)
            .WithMethods("GET", "POST")
            .WithHeaders("Authorization", "Content-Type", "Idempotency-Key")
            .WithExposedHeaders("Idempotent-Replayed")));
    }
}
