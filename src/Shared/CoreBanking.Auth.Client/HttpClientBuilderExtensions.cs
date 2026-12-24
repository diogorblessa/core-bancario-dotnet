using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CoreBanking.Auth.Client;

public static class HttpClientBuilderExtensions
{
    // Reads ClientCredentialsOptions from the section and checks them at startup. The token is requested by another
    // HttpClient ("<name>-token"), because this one would ask itself for a token first.
    public static IHttpClientBuilder AddClientCredentials(this IHttpClientBuilder builder, string configurationSection)
    {
        builder.Services.AddOptions<ClientCredentialsOptions>(builder.Name)
            .BindConfiguration(configurationSection)
            .Validate(
                options => options.TokenEndpoint is { IsAbsoluteUri: true } url
                    && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps),
                $"{configurationSection}:{nameof(ClientCredentialsOptions.TokenEndpoint)} must be an absolute http or https URL.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ClientId),
                $"{configurationSection}:{nameof(ClientCredentialsOptions.ClientId)} is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ClientSecret),
                $"{configurationSection}:{nameof(ClientCredentialsOptions.ClientSecret)} is required.")
            .ValidateOnStart();
        builder.Services.TryAddSingleton(TimeProvider.System);

        var tokenClient = $"{builder.Name}-token";
        builder.Services.AddHttpClient(tokenClient);

        return builder.AddHttpMessageHandler(services => new ClientCredentialsHandler(
            services.GetRequiredService<IOptionsMonitor<ClientCredentialsOptions>>().Get(builder.Name),
            services.GetRequiredService<IHttpClientFactory>().CreateClient(tokenClient),
            services.GetRequiredService<TimeProvider>()));
    }
}
