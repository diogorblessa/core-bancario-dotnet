namespace CoreBanking.Auth.Client.Tests;

public sealed class BaseAddressExtensionsTests
{
    [Theory]
    [InlineData("http://api.test", "http://api.test/loans")]
    [InlineData("http://api.test/api/ledger", "http://api.test/api/ledger/loans")]
    [InlineData("http://api.test/api/ledger/", "http://api.test/api/ledger/loans")]
    public void AsBaseAddress_KeepsThePrefix(string address, string expected) =>
        Assert.Equal(new Uri(expected), new Uri(new Uri(address).AsBaseAddress(), "loans"));
}
