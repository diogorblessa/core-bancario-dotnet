using System.Net.Http.Headers;
using System.Text;

using Microsoft.AspNetCore.Hosting;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// A body the API cannot read is rejected before any handler runs, so no database is needed.
// Development and Production take different paths for these errors: both must answer the same ProblemDetails.
public sealed class RequestErrorTests
{
    private const string UnusedDatabase = "Server=127.0.0.1,1;Database=CoreBanking;TrustServerCertificate=True";

    [Theory]
    [InlineData("Development", """{"accountId":""")]
    [InlineData("Production", """{"accountId":""")]
    [InlineData("Production", """{"accountId":"6aa4c468-cdda-4555-9662-1be5baefe59e","amount":1,"bookingDate":"2026-13-01"}""")]
    [InlineData("Production", """{"accountId":"6aa4c468-cdda-4555-9662-1be5baefe59e","amount":1e30}""")]
    public async Task Post_UnreadableBody_Returns400WithCode(string environment, string body)
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new LedgerApiFactory(UnusedDatabase).WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/deposits")
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await factory.CreateClient().SendAsync(request, ct);

        await response.AssertProblemAsync(400, "request.invalid", ct);
    }
}
