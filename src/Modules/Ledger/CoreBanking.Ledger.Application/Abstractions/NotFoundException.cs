namespace CoreBanking.Ledger.Application.Abstractions;

// Key is the id, or the code when the lookup is by code.
public sealed class NotFoundException(string resource, string key) : Exception($"{resource} {key} was not found.")
{
    public NotFoundException(string resource, Guid id)
        : this(resource, id.ToString())
    {
    }

    public string Resource { get; } = resource;

    public string Key { get; } = key;
}
