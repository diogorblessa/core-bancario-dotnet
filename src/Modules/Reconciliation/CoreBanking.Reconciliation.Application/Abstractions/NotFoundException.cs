namespace CoreBanking.Reconciliation.Application.Abstractions;

// Key is how the resource was looked up, for example a date as yyyy-MM-dd.
public sealed class NotFoundException(string resource, string key) : Exception($"{resource} {key} was not found.")
{
    public string Resource { get; } = resource;

    public string Key { get; } = key;
}
