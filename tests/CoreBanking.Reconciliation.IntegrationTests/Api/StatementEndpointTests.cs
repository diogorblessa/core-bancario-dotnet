using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Statements;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// Each test uses its own date, because the statements of every test share one database.
[Collection(ReconciliationCollection.Name)]
public sealed class StatementEndpointTests(ReconciliationFixture fixture) : IDisposable
{
    private const string Header = "external_reference,date,amount";

    private readonly ReconciliationServiceFactory _api = new(fixture.Configuration.GetConnectionString("Reconciliation")!);

    [Fact]
    public async Task UploadValidCsv_Returns200AndStoresLines()
    {
        var date = new DateOnly(2026, 3, 2);

        var response = await UploadAsync(date, Utf8($"{Header}\nDEP-1,2026-03-02,100.00\nSAQ-1,2026-03-02,-40.50\n"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var statement = await GetStoredAsync(date);
        Assert.Equal(
            [new StatementLine(2, "DEP-1", date, 100m), new StatementLine(3, "SAQ-1", date, -40.50m)],
            statement.Lines.OrderBy(l => l.LineNumber));
    }

    [Fact]
    public async Task UploadWithUtf8Bom_IsAccepted()
    {
        var date = new DateOnly(2026, 3, 3);
        byte[] bom = [0xEF, 0xBB, 0xBF];

        var response = await UploadAsync(date, [.. bom, .. Utf8($"{Header}\nDEP-1,2026-03-03,100.00\n")]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single((await GetStoredAsync(date)).Lines);
    }

    [Fact]
    public async Task Reupload_ReplacesStoredLines()
    {
        var date = new DateOnly(2026, 3, 4);
        await UploadAsync(date, Utf8($"{Header}\nDEP-1,2026-03-04,100.00\nDEP-2,2026-03-04,50.00\n"));

        var response = await UploadAsync(date, Utf8($"{Header}\nDEP-3,2026-03-04,30.00\n"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("DEP-3", Assert.Single((await GetStoredAsync(date)).Lines).ExternalReference);
    }

    [Fact]
    public async Task UploadLatin1_Returns422InvalidEncoding()
    {
        var date = new DateOnly(2026, 3, 5);

        // "DEPÓSITO" saved as Latin-1: 0xD3 alone is not valid UTF-8.
        var csv = Encoding.Latin1.GetBytes($"{Header}\nDEPÓSITO-1,2026-03-05,100.00\n");
        var response = await UploadAsync(date, csv);

        await AssertProblemAsync(response, 422, "statement.invalid_encoding");
        Assert.Null(await FindStoredAsync(date));
    }

    [Fact]
    public async Task UploadInvalidLines_Returns422WithErrors()
    {
        var date = new DateOnly(2026, 3, 6);

        var response = await UploadAsync(
            date, Utf8($"{Header}\nDEP-1,2026-03-06,100.00\nDEP-2,2026-03-06,1.234,56\nDEP-3,2026-03-07,30.00\n"));

        var problem = await AssertProblemAsync(response, 422, "statement.invalid_lines");
        var errors = ((JsonElement)problem.Extensions["errors"]!).EnumerateArray()
            .Select(e => (e.GetProperty("line").GetInt32(), e.GetProperty("code").GetString()));
        Assert.Equal([(3, "invalid_field_count"), (4, "date_mismatch")], errors);
        Assert.Equal(2, ((JsonElement)problem.Extensions["invalidLineCount"]!).GetInt32());
        Assert.Null(await FindStoredAsync(date));
    }

    // Under the 5 MB cap (about 1.2 MB here), but over the line limit: rejected before anything is matched or stored.
    [Fact]
    public async Task UploadTooManyLines_Returns422()
    {
        var date = new DateOnly(2026, 3, 8);
        var rows = string.Concat(Enumerable.Range(1, 50_001).Select(i => $"D{i},2026-03-08,1\n"));

        var response = await UploadAsync(date, Utf8($"{Header}\n{rows}"));

        await AssertProblemAsync(response, 422, "statement.too_many_lines");
        Assert.Null(await FindStoredAsync(date));
    }

    // Form binding throws BadHttpRequestException, which the service answers like any other rejection.
    [Fact]
    public async Task UploadWithoutDate_Returns400RequestInvalid()
    {
        using var content = new MultipartFormDataContent
        {
            { new ByteArrayContent(Utf8($"{Header}\n")), "file", "extrato.csv" },
        };

        var response = await _api.CreateClient().PostAsync("/statements", content, TestContext.Current.CancellationToken);

        await AssertProblemAsync(response, 400, "request.invalid");
    }

    // The in-memory test server does not limit the body size, so this test runs the service on a real Kestrel.
    // With "Expect: 100-continue" (curl sends it above 1 MB), Kestrel refuses by Content-Length before the body is sent.
    // Without it, Kestrel closes the connection while the client is still sending, and the client loses the response.
    [Fact]
    public async Task UploadTooLarge_Returns413()
    {
        var date = new DateOnly(2026, 3, 9);
        var line = Utf8("DEP-1,2026-03-09,100.00\n");
        var lines = Enumerable.Repeat(line, (5 * 1024 * 1024 / line.Length) + 1).SelectMany(b => b);
        _api.UseKestrel(0);
        _api.StartServer();

        var response = await UploadAsync(date, [.. Utf8($"{Header}\n"), .. lines], expectContinue: true);

        await AssertProblemAsync(response, 413, "request.too_large");
        Assert.Null(await FindStoredAsync(date));
    }

    public void Dispose() => _api.Dispose();

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private async Task<HttpResponseMessage> UploadAsync(DateOnly date, byte[] csv, bool expectContinue = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/statements")
        {
            Content = new MultipartFormDataContent
            {
                { new StringContent(date.ToString("yyyy-MM-dd")), "date" },
                { new ByteArrayContent(csv), "file", "extrato.csv" },
            },
        };
        request.Headers.ExpectContinue = expectContinue;

        return await _api.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<Statement> GetStoredAsync(DateOnly date) =>
        await FindStoredAsync(date) ?? throw new InvalidOperationException($"No statement stored for {date}.");

    private async Task<Statement?> FindStoredAsync(DateOnly date)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStatementRepository>()
            .GetAsync(date, TestContext.Current.CancellationToken);
    }

    private static async Task<ProblemDetails> AssertProblemAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(code, problem.Extensions["code"]?.ToString());
        return problem;
    }
}
