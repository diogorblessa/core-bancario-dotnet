using System.Net.Http.Headers;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CoreBanking.Testing.Auth;

public static class TestJwtBearer
{
    // The host keeps its own authentication setup. Only the issuer and the keys change: they come from here instead of
    // the metadata a real host downloads from Keycloak.
    public static IWebHostBuilder UseTestJwtBearer(this IWebHostBuilder builder) =>
        builder
            .UseSetting("Auth:Authority", TestTokens.Issuer)
            .ConfigureTestServices(services => services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                options => options.Configuration = new OpenIdConnectConfiguration
                {
                    Issuer = TestTokens.Issuer,
                    SigningKeys = { TestTokens.SigningKey },
                }));

    public static HttpClient WithToken(this HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    public static HttpClient WithoutToken(this HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization = null;

        return client;
    }
}
