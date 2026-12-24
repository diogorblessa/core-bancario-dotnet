using System.Net;
using System.Text.Json.Nodes;

using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// The document describes what the API really sends and accepts: the frontend's types are generated from it.
// Building it touches no database.
public sealed class OpenApiDocumentTests
{
    private const string UnusedDatabase = "Server=127.0.0.1,1;Database=CoreBanking;TrustServerCertificate=True";

    [Fact]
    public async Task Document_DescribesClosePeriodResponse()
    {
        var document = await GetDocumentAsync();

        var responses = document["paths"]!["/periods/{period}/close"]!["post"]!["responses"]!;

        Assert.Equal("#/components/schemas/AccountingPeriodView", SchemaReference(responses["200"], "application/json"));
        Assert.Equal("#/components/schemas/ProblemDetails", SchemaReference(responses["422"], "application/problem+json"));
    }

    [Fact]
    public async Task Document_DescribesEnumsAsStrings()
    {
        var document = await GetDocumentAsync();

        var values = Schema(document, "PostingSide")["enum"]!.AsArray().Select(value => value!.GetValue<string>());

        Assert.Equal(["Debit", "Credit"], values);
    }

    // Response and request: the same converter hides the type of both.
    [Theory]
    [InlineData("BalanceView", "balance")]
    [InlineData("DepositRequest", "amount")]
    public async Task Document_DescribesMoneyWithTwoDecimals(string schema, string property)
    {
        var document = await GetDocumentAsync();

        var money = Schema(document, schema)["properties"]![property]!;

        Assert.Equal("number", money["type"]!.ToJsonString().Trim('"'));
        Assert.Equal(0.01m, money["multipleOf"]!.GetValue<decimal>());
    }

    // The web defaults also read numbers sent as text, so the generator describes an integer as "integer or string".
    [Fact]
    public async Task Document_DescribesIntegersAsIntegers()
    {
        var document = await GetDocumentAsync();

        var number = Schema(document, "InstallmentView")["properties"]!["number"]!;

        Assert.Equal("integer", number["type"]!.ToJsonString().Trim('"'));
        Assert.Null(number["pattern"]);
    }

    // Only what the API accepts missing is optional: a missing externalReference is a 422.
    [Theory]
    [InlineData("DepositRequest", new[] { "accountId", "amount", "externalReference" })]
    [InlineData("WithdrawalRequest", new[] { "accountId", "amount", "externalReference" })]
    [InlineData("TransferRequest", new[] { "fromAccountId", "toAccountId", "amount" })]
    [InlineData("ReversalRequest", new string[0])]
    [InlineData("GrantLoanRequest", new[] { "customerId", "principal", "installments" })]
    [InlineData("PayInstallmentRequest", new[] { "number", "amount" })]
    public async Task Document_RequiresOnlyMandatoryRequestFields(string schema, string[] expected)
    {
        var document = await GetDocumentAsync();

        var required = Schema(document, schema)["required"]?.AsArray().Select(name => name!.GetValue<string>()) ?? [];

        Assert.Equal(expected.Order(), required.Order());
    }

    // The generator cannot look inside IdempotentResponse: a write without Produces<T> would have no schema here.
    [Fact]
    public async Task Document_EveryPostDeclaresSuccessSchema()
    {
        var document = await GetDocumentAsync();

        var posts = Posts(document);

        Assert.NotEmpty(posts);
        Assert.All(posts, post =>
        {
            var successes = post.Operation["responses"]!.AsObject().Where(response => response.Key.StartsWith('2')).ToList();

            Assert.NotEmpty(successes);
            Assert.All(successes, success =>
                Assert.True(success.Key == "204" || SchemaReference(success.Value, "application/json") is not null, post.Path));
        });
    }

    // IdempotencyFilter reads the header, not a handler parameter, so the generator does not see it either.
    [Fact]
    public async Task Document_EveryPostRequiresIdempotencyKey()
    {
        var document = await GetDocumentAsync();

        Assert.All(Posts(document), post =>
        {
            var header = post.Operation["parameters"]?.AsArray()
                .SingleOrDefault(parameter => parameter!["name"]!.GetValue<string>() == "Idempotency-Key");

            Assert.True(header is not null, post.Path);
            Assert.Equal("header", header["in"]!.GetValue<string>());
            Assert.True(header["required"]!.GetValue<bool>());
        });
    }

    // Clients decide by the code, never by the text.
    [Fact]
    public async Task Document_DescribesProblemCode()
    {
        var document = await GetDocumentAsync();

        Assert.Equal("string", Schema(document, "ProblemDetails")["properties"]!["code"]!["type"]!.GetValue<string>());
    }

    // The Swagger UI logs in with it, and the document says that every route needs a token.
    [Fact]
    public async Task Document_DescribesLoginWithAuthorizationCode()
    {
        var document = await GetDocumentAsync();

        var flow = document["components"]!["securitySchemes"]!["oauth2"]!["flows"]!["authorizationCode"]!;

        Assert.Equal($"{TestTokens.Issuer}/protocol/openid-connect/auth", flow["authorizationUrl"]!.GetValue<string>());
        Assert.Equal($"{TestTokens.Issuer}/protocol/openid-connect/token", flow["tokenUrl"]!.GetValue<string>());
        Assert.NotNull(Assert.Single(document["security"]!.AsArray())!["oauth2"]);
    }

    [Fact]
    public async Task Document_EveryOperationDeclares401And403()
    {
        var document = await GetDocumentAsync();

        var operations = document["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject()).ToList();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation => Assert.All(["401", "403"], status => Assert.Equal(
            "#/components/schemas/ProblemDetails",
            SchemaReference(operation.Value!["responses"]![status], "application/problem+json"))));
    }

    // The page loads before the login, and it reads the document to know how to log in.
    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task OpenApi_WhenEnabled_AnswersWithoutToken(string path)
    {
        await using var factory = CreateFactory(openApiEnabled: true);

        var response = await factory.CreateClient().WithoutToken().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task OpenApi_WhenDisabled_Returns404(string path)
    {
        await using var factory = CreateFactory(openApiEnabled: false);

        var response = await factory.CreateClient().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Production, so that appsettings.Development.json does not decide the result.
    private static WebApplicationFactory<Program> CreateFactory(bool openApiEnabled) =>
        new LedgerApiFactory(UnusedDatabase).WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");

            if (openApiEnabled)
            {
                builder.UseSetting("OpenApi:Enabled", "true");
            }
        });

    private static async Task<JsonNode> GetDocumentAsync()
    {
        await using var factory = CreateFactory(openApiEnabled: true);

        var json = await factory.CreateClient().GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        return JsonNode.Parse(json)!;
    }

    private static List<(string Path, JsonNode Operation)> Posts(JsonNode document) =>
        [.. document["paths"]!.AsObject()
            .Where(path => path.Value!["post"] is not null)
            .Select(path => (path.Key, path.Value!["post"]!))];

    private static JsonNode Schema(JsonNode document, string name) => document["components"]!["schemas"]![name]!;

    private static string? SchemaReference(JsonNode? response, string contentType) =>
        response?["content"]?[contentType]?["schema"]?["$ref"]?.GetValue<string>();
}
