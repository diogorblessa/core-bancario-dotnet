using CoreBanking.Hosting.Auth;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace CoreBanking.Hosting.OpenApi;

// Says in the document that every route needs a token, and where to log in for one. The Swagger UI's Authorize button
// reads it from here.
public sealed class LoginDocumentTransformer(IOptions<AuthOptions> auth) : IOpenApiDocumentTransformer
{
    private const string Scheme = "oauth2";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        // Keycloak's addresses under the issuer.
        var endpoints = $"{auth.Value.Authority}/protocol/openid-connect";

        document.AddComponent(Scheme, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Flows = new OpenApiOAuthFlows
            {
                AuthorizationCode = new OpenApiOAuthFlow
                {
                    AuthorizationUrl = new Uri($"{endpoints}/auth"),
                    TokenUrl = new Uri($"{endpoints}/token"),
                    Scopes = new Dictionary<string, string>(),
                },
            },
        });
        document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, document)] = [] }];

        return Task.CompletedTask;
    }
}
