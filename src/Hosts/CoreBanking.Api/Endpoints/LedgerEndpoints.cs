using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Requests;
using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Accounts;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Application.Deposits;
using CoreBanking.Ledger.Application.Entries;
using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Transfers;
using CoreBanking.Ledger.Application.Withdrawals;
using CoreBanking.Ledger.Domain;

using Microsoft.AspNetCore.Http.HttpResults;

namespace CoreBanking.Api.Endpoints;

// Writes go through HandlerRunner (new scope and retry on each attempt). Reads use the request's scope.
// Errors are exceptions, turned into ProblemDetails by LedgerExceptionHandler.
public static class LedgerEndpoints
{
    public static IEndpointRouteBuilder MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/customers", CreateCustomerAsync);
        app.MapPost("/deposits", DepositAsync);
        app.MapPost("/withdrawals", WithdrawAsync);
        app.MapPost("/transfers", TransferAsync);
        app.MapPost("/journal-entries/{id:guid}/reversal", ReverseAsync);
        app.MapPost("/accounts/{id:guid}/close", CloseAccountAsync);
        app.MapPost("/periods/{period}/close", ClosePeriodAsync);
        app.MapGet("/periods/{period}", GetPeriodAsync);
        app.MapGet("/accounts/{id:guid}/balance", GetBalanceAsync);
        app.MapGet("/accounts/{id:guid}/entries", GetEntriesAsync);

        return app;
    }

    private static async Task<Created<CustomerCreated>> CreateCustomerAsync(
        CreateCustomerRequest request, HandlerRunner runner, CancellationToken ct)
    {
        // CpfNumber.Parse expects a string, so a missing document is rejected here.
        if (string.IsNullOrWhiteSpace(request.Document))
        {
            throw new DomainException("customer.document_required", "Customer document is required.");
        }

        var command = new CreateCustomerCommand(request.Name ?? string.Empty, request.Document);
        var created = await runner.RunAsync<CreateCustomerHandler, CustomerCreated>(
            (handler, token) => handler.HandleAsync(command, token), ct);

        // No Location header: there is no GET route for a customer yet.
        return TypedResults.Created(default(string), created);
    }

    private static async Task<Created<PostingResult>> DepositAsync(
        DepositRequest request, HandlerRunner runner, CancellationToken ct)
    {
        var command = new DepositCommand(
            request.AccountId, request.Amount, request.BookingDate, request.ExternalReference ?? string.Empty, request.Description);
        var result = await runner.RunAsync<DepositHandler, PostingResult>(
            (handler, token) => handler.HandleAsync(command, token), ct);

        return TypedResults.Created(default(string), result);
    }

    private static async Task<Created<PostingResult>> WithdrawAsync(
        WithdrawalRequest request, HandlerRunner runner, CancellationToken ct)
    {
        var command = new WithdrawalCommand(
            request.AccountId, request.Amount, request.BookingDate, request.ExternalReference ?? string.Empty, request.Description);
        var result = await runner.RunAsync<WithdrawalHandler, PostingResult>(
            (handler, token) => handler.HandleAsync(command, token), ct);

        return TypedResults.Created(default(string), result);
    }

    private static async Task<Created<PostingResult>> TransferAsync(
        TransferRequest request, HandlerRunner runner, CancellationToken ct)
    {
        var command = new TransferCommand(
            request.FromAccountId, request.ToAccountId, request.Amount, request.BookingDate, request.Description);
        var result = await runner.RunAsync<TransferHandler, PostingResult>(
            (handler, token) => handler.HandleAsync(command, token), ct);

        return TypedResults.Created(default(string), result);
    }

    private static async Task<Created<PostingResult>> ReverseAsync(Guid id, HandlerRunner runner, CancellationToken ct)
    {
        var result = await runner.RunAsync<ReverseJournalEntryHandler, PostingResult>(
            (handler, token) => handler.HandleAsync(new ReverseJournalEntryCommand(id), token), ct);

        return TypedResults.Created(default(string), result);
    }

    private static async Task<NoContent> CloseAccountAsync(Guid id, HandlerRunner runner, CancellationToken ct)
    {
        await runner.RunAsync<CloseAccountHandler>(
            (handler, token) => handler.HandleAsync(new CloseAccountCommand(id), token), ct);

        return TypedResults.NoContent();
    }

    private static async Task<Ok<AccountingPeriodView>> ClosePeriodAsync(
        string period, HandlerRunner runner, CancellationToken ct)
    {
        var result = await runner.RunAsync<CloseAccountingPeriodHandler, AccountingPeriodView>(
            (handler, token) => handler.HandleAsync(new CloseAccountingPeriodCommand(period), token), ct);

        return TypedResults.Ok(result);
    }

    private static async Task<Ok<AccountingPeriodView>> GetPeriodAsync(
        string period, GetAccountingPeriodHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetAccountingPeriodQuery(period), ct));

    private static async Task<Ok<BalanceView>> GetBalanceAsync(
        Guid id, DateOnly? asOf, GetBalanceHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetBalanceQuery(id, asOf), ct));

    private static async Task<Ok<IReadOnlyList<AccountStatementLine>>> GetEntriesAsync(
        Guid id, GetAccountEntriesHandler handler, CancellationToken ct, int page = 1, int pageSize = 50) =>
        TypedResults.Ok(await handler.HandleAsync(new GetAccountEntriesQuery(id, page, pageSize), ct));
}
