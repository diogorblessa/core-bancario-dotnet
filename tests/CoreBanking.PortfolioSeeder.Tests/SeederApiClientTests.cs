using System.Net;
using System.Net.Http.Json;

namespace CoreBanking.PortfolioSeeder.Tests;

public sealed class SeederApiClientTests
{
    // Behind the public address, the API is under a prefix.
    [Fact]
    public async Task BaseAddressWithPrefix_KeepsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/api/ledger/") };
        var api = new SeederApiClient(http);
        var id = Guid.NewGuid();
        var date = new DateOnly(2026, 1, 5);

        await api.CreateCustomerAsync("c", new PlannedCustomer(1, "Ana", "52998224725"), ct);
        await api.DepositAsync("d", id, new PlannedDeposit(1, 1, 10m, date), ct);
        await api.GrantLoanAsync("l", id, new PlannedLoan(1, 1, 10m, date, []), ct);
        await Assert.ThrowsAsync<SeederApiException>(() => api.PayAsync("p", id, new PlannedPayment(1, 1, 10m, date), ct));
        await Assert.ThrowsAsync<SeederApiException>(() => api.ClosePeriodAsync("f", "2026-01", ct));

        Assert.Equal(5, handler.Paths.Count);
        Assert.All(handler.Paths, path => Assert.StartsWith("/api/ledger/", path, StringComparison.Ordinal));
    }

    // Answers 201 to everything, which the last two calls do not expect.
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { Id = Guid.NewGuid(), CustomerId = Guid.NewGuid(), AccountId = Guid.NewGuid() }),
            });
        }
    }
}
