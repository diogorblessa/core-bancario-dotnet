namespace CoreBanking.Auth.Client;

public static class BaseAddressExtensions
{
    // For HttpClient.BaseAddress when the API may be under a prefix (http://host/api/ledger): without the slash at the
    // end, HttpClient drops the last segment. For the same reason, the paths of the requests do not start with a slash.
    public static Uri AsBaseAddress(this Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
}
