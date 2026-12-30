using System.Net;
using System.Net.Http.Json;

using CoreBanking.RegulatoryReporting.Worker.Api;

namespace CoreBanking.RegulatoryReporting.Tests;

// Answers each request with what respond returns for its path and query, and keeps the requests for the asserts.
internal sealed class FakeApiHandler(Func<string, object> respond) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    public static CoreBankingApiClient Client(FakeApiHandler handler, string baseAddress = "http://api.test") =>
        new(new HttpClient(handler) { BaseAddress = new Uri(baseAddress) });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var pathAndQuery = request.RequestUri!.PathAndQuery;
        Requests.Add(pathAndQuery);

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(respond(pathAndQuery)) });
    }
}
