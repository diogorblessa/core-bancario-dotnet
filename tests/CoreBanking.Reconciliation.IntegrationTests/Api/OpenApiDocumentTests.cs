using System.Net;
using System.Text.Json.Nodes;

using CoreBanking.Reconciliation.Service;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// The document describes what the service really sends: the frontend's types are generated from it.
// Building it touches no database.
public sealed class OpenApiDocumentTests
{
    private const string UnusedDatabase =
        "Server=127.0.0.1,1;Database=CoreBankingReconciliation;TrustServerCertificate=True";

    [Fact]
    public async Task Document_DescribesReconciliationStatusAsStrings()
    {
        var schemas = await GetSchemasAsync();

        var values = schemas["ReconciliationStatus"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>());

        Assert.Equal(["Matched", "MissingInLedger", "MissingInStatement", "AmountMismatch"], values);
    }

    [Fact]
    public async Task Document_DescribesNumbersAsNumbers()
    {
        var schemas = await GetSchemasAsync();

        Assert.Equal("\"integer\"", schemas["ReconciliationView"]!["properties"]!["totalItems"]!["type"]!.ToJsonString());
    }

    // An amount is null when the item exists on one side only.
    [Fact]
    public async Task Document_DescribesNullableMoneyWithTwoDecimals()
    {
        var schemas = await GetSchemasAsync();

        var amount = schemas["ReconciliationItemView"]!["properties"]!["ledgerAmount"]!;

        Assert.Equal(["null", "number"], amount["type"]!.AsArray().Select(type => type!.GetValue<string>()).Order());
        Assert.Equal(0.01m, amount["multipleOf"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Document_DescribesProblemCode()
    {
        var schemas = await GetSchemasAsync();

        Assert.Equal("string", schemas["ProblemDetails"]!["properties"]!["code"]!["type"]!.GetValue<string>());
    }

    // The page loads before the login, and it reads the document to know how to log in.
    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task OpenApi_WhenEnabled_AnswersWithoutToken(string path)
    {
        await using var service = CreateFactory(openApiEnabled: true);

        var response = await service.CreateClient().WithoutToken().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task OpenApi_WhenDisabled_Returns404(string path)
    {
        await using var service = CreateFactory(openApiEnabled: false);

        var response = await service.CreateClient().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Production, so that appsettings.Development.json does not decide the result.
    private static WebApplicationFactory<ReconciliationServiceAssembly> CreateFactory(bool openApiEnabled) =>
        new ReconciliationServiceFactory(UnusedDatabase).WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");

            if (openApiEnabled)
            {
                builder.UseSetting("OpenApi:Enabled", "true");
            }
        });

    private static async Task<JsonNode> GetSchemasAsync()
    {
        await using var service = CreateFactory(openApiEnabled: true);

        var json = await service.CreateClient().GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        return JsonNode.Parse(json)!["components"]!["schemas"]!;
    }
}
