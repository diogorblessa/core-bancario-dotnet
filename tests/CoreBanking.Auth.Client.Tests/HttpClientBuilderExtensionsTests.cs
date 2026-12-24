using System.Net;
using System.Net.Http.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CoreBanking.Auth.Client.Tests;

public sealed class HttpClientBuilderExtensionsTests
{
    [Fact]
    public async Task AddClientCredentials_SendsTokenOfTheConfiguredClient()
    {
        var token = new RecordingHandler(new { access_token = "abc", expires_in = 300 });
        var api = new RecordingHandler(new { });
        await using var services = BuildServices("http://keycloak.test/token", "secret", token, api);

        await services.GetRequiredService<IHttpClientFactory>().CreateClient("api")
            .GetAsync("http://api.test/loans", TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("http://keycloak.test/token"), Assert.Single(token.Requests).RequestUri);
        Assert.Equal("Bearer abc", Assert.Single(api.Requests).Headers.Authorization?.ToString());
    }

    // The check a host runs at startup.
    [Theory]
    [InlineData("", "secret", "Auth:TokenEndpoint")]
    [InlineData("/token", "secret", "Auth:TokenEndpoint")]
    [InlineData("http://keycloak.test/token", "", "Auth:ClientSecret")]
    public void AddClientCredentials_InvalidOptions_FailAtStartup(string tokenEndpoint, string clientSecret, string expectedInMessage)
    {
        using var services = BuildServices(tokenEndpoint, clientSecret, new RecordingHandler(new { }), new RecordingHandler(new { }));

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains(expectedInMessage, error.Message, StringComparison.Ordinal);
    }

    private static ServiceProvider BuildServices(
        string tokenEndpoint, string clientSecret, HttpMessageHandler token, HttpMessageHandler api)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:TokenEndpoint"] = tokenEndpoint,
            ["Auth:ClientId"] = "worker",
            ["Auth:ClientSecret"] = clientSecret,
        }).Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration);
        services.AddHttpClient("api").ConfigurePrimaryHttpMessageHandler(() => api).AddClientCredentials("Auth");
        services.AddHttpClient("api-token").ConfigurePrimaryHttpMessageHandler(() => token);

        return services.BuildServiceProvider();
    }

    private sealed class RecordingHandler(object answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(answer) });
        }
    }
}
