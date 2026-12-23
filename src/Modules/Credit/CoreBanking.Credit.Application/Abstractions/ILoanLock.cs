namespace CoreBanking.Credit.Application.Abstractions;

public interface ILoanLock
{
    // Waits for the name and holds it until disposed, across several SaveChanges. Load the contract only after
    // acquiring its lock: whoever held it before may have changed the contract.
    Task<IAsyncDisposable> AcquireAsync(string name, CancellationToken ct);
}
