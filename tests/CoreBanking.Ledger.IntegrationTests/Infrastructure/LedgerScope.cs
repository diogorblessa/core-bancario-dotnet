using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Application.Deposits;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Domain.Periods;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// Resolves the EF Core implementations registered by AddLedgerModule inside one DI scope.
public sealed class LedgerScope(AsyncServiceScope scope) : IAsyncDisposable
{
    public IAccountRepository Accounts => Get<IAccountRepository>();

    public IJournalEntryRepository Entries => Get<IJournalEntryRepository>();

    public ICustomerRepository Customers => Get<ICustomerRepository>();

    public IAccountingCalendarRepository Calendars => Get<IAccountingCalendarRepository>();

    public IIdempotencyStore Idempotency => Get<IIdempotencyStore>();

    public IUnitOfWork UnitOfWork => Get<IUnitOfWork>();

    // Direct access for tables that have no repository, such as the outbox.
    public LedgerDbContext Db => Get<LedgerDbContext>();

    public Task<CustomerCreated> CreateCustomerAsync(CancellationToken ct) =>
        new CreateCustomerHandler(Customers, Accounts, UnitOfWork)
            .HandleAsync(new CreateCustomerCommand("Cliente Fictício", TestCpf.Next()), ct);

    public Task<PostingResult> DepositAsync(Guid accountId, decimal amount, DateOnly bookingDate, CancellationToken ct)
    {
        var workflow = new PostingWorkflow(
            Accounts, Entries, Calendars, UnitOfWork, TimeProvider.System, NullLogger<PostingWorkflow>.Instance);

        return new DepositHandler(Accounts, workflow, TimeProvider.System)
            .HandleAsync(new DepositCommand(accountId, amount, bookingDate, "EXT-TEST", null), ct);
    }

    // Tests share one calendar, so each test closes whichever period comes next, starting at the seeded 2026-01.
    public async Task<AccountingPeriod> NextPeriodToCloseAsync(CancellationToken ct) =>
        (await Calendars.GetAsync(ct)).NextToClose;

    public ValueTask DisposeAsync() => scope.DisposeAsync();

    private T Get<T>()
        where T : notnull => scope.ServiceProvider.GetRequiredService<T>();
}
