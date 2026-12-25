using System.Data.SqlTypes;
using System.Net;
using System.Text.Json;

using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// The database is shared by the collection, so each test searches for a part of the name that only it uses.
[Collection(SqlServerCollection.Name)]
public sealed class CustomerListEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    private readonly string _tag = Guid.NewGuid().ToString("N");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WithoutCustomers_Returns200Empty()
    {
        var list = await ListAsync($"search={_tag}");

        Assert.Equal(0, list.GetProperty("totalItems").GetInt32());
        Assert.Empty(list.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task List_ReturnsCustomerWithAccountAndMaskedDocument()
    {
        var document = TestCpf.Next();
        var created = await _client.CreateCustomerAsync($"Ana {_tag}", document, Ct);

        var list = await ListAsync($"search={_tag}");

        var item = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal(created.CustomerId, item.GetProperty("customerId").GetGuid());
        Assert.Equal($"Ana {_tag}", item.GetProperty("name").GetString());
        Assert.Equal($"***.{document[3..6]}.{document[6..9]}-**", item.GetProperty("document").GetString());
        Assert.Equal(created.AccountId, item.GetProperty("accountId").GetGuid());
        Assert.Equal(created.AccountCode, item.GetProperty("accountCode").GetString());
        Assert.Equal("Active", item.GetProperty("accountStatus").GetString());
    }

    // In the middle of the name and in another case, as someone types it.
    [Fact]
    public async Task List_SearchByNamePart_Filters()
    {
        await _client.CreateCustomerAsync($"Ana {_tag} Souza", TestCpf.Next(), Ct);
        await _client.CreateCustomerAsync($"Bruno {_tag} Lima", TestCpf.Next(), Ct);

        var list = await ListAsync($"search={_tag.ToUpperInvariant()}%20sou");

        Assert.Equal(1, list.GetProperty("totalItems").GetInt32());
        Assert.Equal([$"Ana {_tag} Souza"], Names(list));
    }

    [Theory]
    [InlineData("joao conceicao")]
    [InlineData("João Conceição")]
    public async Task List_SearchIgnoresAccents(string typed)
    {
        await _client.CreateCustomerAsync($"João Conceição {_tag}", TestCpf.Next(), Ct);
        await _client.CreateCustomerAsync($"Joao Conceicao {_tag}", TestCpf.Next(), Ct);

        var list = await ListAsync($"search={Uri.EscapeDataString($"{typed} {_tag}")}");

        Assert.Equal(2, list.GetProperty("totalItems").GetInt32());
    }

    // % and _ are wildcards in SQL, not in a name.
    [Fact]
    public async Task List_SearchWithSqlWildcard_IsLiteral()
    {
        await _client.CreateCustomerAsync($"Ana {_tag}", TestCpf.Next(), Ct);

        var list = await ListAsync($"search=Ana%25{_tag}");

        Assert.Equal(0, list.GetProperty("totalItems").GetInt32());
    }

    // SQL Server refuses a LIKE pattern above 4,000 characters, and the API answered 500.
    [Fact]
    public async Task List_SearchLongerThanAnyName_Returns200Empty()
    {
        var list = await ListAsync($"search={new string('a', 5000)}");

        Assert.Equal(0, list.GetProperty("totalItems").GetInt32());
    }

    [Theory]
    [InlineData("pageSize=1")]
    [InlineData("search=&pageSize=1")]
    [InlineData("search=%20%20&pageSize=1")]
    public async Task List_WithoutSearch_ReturnsEveryone(string query)
    {
        await _client.CreateCustomerAsync($"Ana{_tag}", TestCpf.Next(), Ct);
        await _client.CreateCustomerAsync($"Bruno{_tag}", TestCpf.Next(), Ct);
        await using var scope = fixture.CreateScope();

        var list = await ListAsync(query);

        Assert.Equal(scope.Db.Customers.Count(), list.GetProperty("totalItems").GetInt32());
        Assert.Single(list.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task List_OrdersByNameThenId()
    {
        await _client.CreateCustomerAsync($"{_tag} Carla", TestCpf.Next(), Ct);
        var sameName = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            sameName.Add((await _client.CreateCustomerAsync($"{_tag} Ana", TestCpf.Next(), Ct)).CustomerId);
        }

        await _client.CreateCustomerAsync($"{_tag} Bruno", TestCpf.Next(), Ct);

        var list = await ListAsync($"search={_tag}");

        Assert.Equal([.. Enumerable.Repeat($"{_tag} Ana", 6), $"{_tag} Bruno", $"{_tag} Carla"], Names(list));

        // SQL Server compares the bytes of a uniqueidentifier in its own order, the one SqlGuid knows.
        var ids = list.GetProperty("items").EnumerateArray().Take(6).Select(i => i.GetProperty("customerId").GetGuid());
        Assert.Equal(sameName.OrderBy(id => new SqlGuid(id)), ids);
    }

    [Fact]
    public async Task List_Paginates()
    {
        foreach (var name in new[] { "Ana", "Bruno", "Carla" })
        {
            await _client.CreateCustomerAsync($"{_tag} {name}", TestCpf.Next(), Ct);
        }

        var first = await ListAsync($"search={_tag}&page=1&pageSize=2");
        var second = await ListAsync($"search={_tag}&page=2&pageSize=2");
        var third = await ListAsync($"search={_tag}&page=3&pageSize=2");

        Assert.Equal([$"{_tag} Ana", $"{_tag} Bruno"], Names(first));
        Assert.Equal([$"{_tag} Carla"], Names(second));
        Assert.Empty(Names(third));
        Assert.All([first, second, third], page => Assert.Equal(3, page.GetProperty("totalItems").GetInt32()));
    }

    [Theory]
    [InlineData("page=0", 422, "query.invalid_page")]
    [InlineData("pageSize=201", 422, "query.invalid_page_size")]
    [InlineData("page=abc", 400, "request.invalid")]
    public async Task List_InvalidPaging_ReturnsSameErrorsAsOtherQueries(string query, int status, string code)
    {
        var response = await _client.GetAsync($"/customers?{query}", Ct);

        await response.AssertProblemAsync(status, code, Ct);
    }

    [Fact]
    public async Task List_ClosedAccount_ShowsClosed()
    {
        var created = await _client.CreateCustomerAsync($"Ana {_tag}", TestCpf.Next(), Ct);
        (await _client.PostAsync($"/accounts/{created.AccountId}/close", null, Ct)).EnsureSuccessStatusCode();

        var list = await ListAsync($"search={_tag}");

        var item = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal("Closed", item.GetProperty("accountStatus").GetString());
    }

    [Fact]
    public async Task List_NeverReturnsFullCpf()
    {
        var document = TestCpf.Next();
        await _client.CreateCustomerAsync($"Ana {_tag}", document, Ct);

        var response = await _client.GetAsync($"/customers?search={_tag}", Ct);

        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains(_tag, body, StringComparison.Ordinal);
        Assert.DoesNotContain(document, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_AsAnalyst_Returns200()
    {
        var response = await fixture.CreateApiClientAs("analyst").GetAsync("/customers", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<JsonElement> ListAsync(string query)
    {
        var response = await _client.GetAsync($"/customers?{query}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));

        return json.RootElement.Clone();
    }

    private static IEnumerable<string?> Names(JsonElement list) =>
        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString());
}
