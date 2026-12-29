using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Idempotency;
using CoreBanking.Api.Requests;
using CoreBanking.Hosting.Auth;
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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CoreBanking.Api.Endpoints;

// Writes need an Idempotency-Key and go through HandlerRunner, which hands them to the ledger's IdempotentExecutor
// (new scope, transaction and retry on each attempt).
// Reads use the request's scope. Errors are exceptions, turned into ProblemDetails by LedgerExceptionHandler.
public static class LedgerEndpoints
{
    public static IEndpointRouteBuilder MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        // Every write can answer 400 (key or body), 409 (conflict) and 422 (rule). IdempotentResponse hides the type of
        // the body from the OpenAPI generator, so each route declares it.
        var writes = app.MapGroup(string.Empty)
            .RequireAuthorization(CoreBankingPolicies.Write)
            .RequireIdempotencyKey()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        writes.MapPost("/customers", CreateCustomerAsync)
            .Produces<CustomerCreated>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        writes.MapPost("/deposits", DepositAsync)
            .Produces<PostingResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        writes.MapPost("/withdrawals", WithdrawAsync)
            .Produces<PostingResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        writes.MapPost("/transfers", TransferAsync)
            .Produces<PostingResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        writes.MapPost("/journal-entries/{id:guid}/reversal", ReverseAsync)
            .Produces<PostingResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType);
        writes.MapPost("/accounts/{id:guid}/close", CloseAccountAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Not in the group above: policies add up, and the close would need both roles.
        app.MapGroup(string.Empty)
            .RequireAuthorization(CoreBankingPolicies.ClosePeriod)
            .RequireIdempotencyKey()
            .MapPost("/periods/{period}/close", ClosePeriodAsync)
            .Produces<AccountingPeriodView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        app.MapGet("/customers", ListCustomersAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        app.MapGet("/customers/{id:guid}", GetCustomerAsync)
            .ProducesProblem(StatusCodes.Status404NotFound);
        app.MapGet("/periods", ListPeriodsAsync);
        app.MapGet("/periods/{period}", GetPeriodAsync)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        app.MapGet("/accounts/{id:guid}/balance", GetBalanceAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        app.MapGet("/accounts/{id:guid}/entries", GetEntriesAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        app.MapGet("/accounts/by-code/{code}/entries", GetDayEntriesAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        app.MapGet("/accounts/by-code/{code}/balance", GetBalanceByCodeAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static Task<IdempotentResponse> CreateCustomerAsync(
        CreateCustomerRequest request, HandlerRunner runner, HttpContext http, CancellationToken ct)
    {
        // CpfNumber.Parse expects a string, so a missing document is rejected here.
        if (string.IsNullOrWhiteSpace(request.Document))
        {
            throw new DomainException("customer.document_required", "Customer document is required.");
        }

        var command = new CreateCustomerCommand(request.Name ?? string.Empty, request.Document);

        // No Location header: the body already has the ids.
        return runner.RunAsync<CreateCustomerHandler, CustomerCreated>(
            http, StatusCodes.Status201Created, (handler, token) => handler.HandleAsync(command, token), ct);
    }

    private static Task<IdempotentResponse> DepositAsync(
        DepositRequest request, HandlerRunner runner, HttpContext http, CancellationToken ct)
    {
        var command = new DepositCommand(
            request.AccountId, request.Amount, request.BookingDate, request.ExternalReference ?? string.Empty, request.Description);

        return runner.RunAsync<DepositHandler, PostingResult>(
            http, StatusCodes.Status201Created, (handler, token) => handler.HandleAsync(command, token), ct);
    }

    private static Task<IdempotentResponse> WithdrawAsync(
        WithdrawalRequest request, HandlerRunner runner, HttpContext http, CancellationToken ct)
    {
        var command = new WithdrawalCommand(
            request.AccountId, request.Amount, request.BookingDate, request.ExternalReference ?? string.Empty, request.Description);

        return runner.RunAsync<WithdrawalHandler, PostingResult>(
            http, StatusCodes.Status201Created, (handler, token) => handler.HandleAsync(command, token), ct);
    }

    private static Task<IdempotentResponse> TransferAsync(
        TransferRequest request, HandlerRunner runner, HttpContext http, CancellationToken ct)
    {
        var command = new TransferCommand(
            request.FromAccountId, request.ToAccountId, request.Amount, request.BookingDate, request.Description);

        return runner.RunAsync<TransferHandler, PostingResult>(
            http, StatusCodes.Status201Created, (handler, token) => handler.HandleAsync(command, token), ct);
    }

    private static Task<IdempotentResponse> ReverseAsync(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReversalRequest? request,
        HandlerRunner runner,
        HttpContext http,
        CancellationToken ct) =>
        runner.RunAsync<ReverseJournalEntryHandler, PostingResult>(
            http,
            StatusCodes.Status201Created,
            (handler, token) => handler.HandleAsync(new ReverseJournalEntryCommand(id, request?.BookingDate), token),
            ct);

    private static Task<IdempotentResponse> CloseAccountAsync(
        Guid id, HandlerRunner runner, HttpContext http, CancellationToken ct) =>
        runner.RunAsync<CloseAccountHandler>(
            http, (handler, token) => handler.HandleAsync(new CloseAccountCommand(id), token), ct);

    private static Task<IdempotentResponse> ClosePeriodAsync(
        string period, HandlerRunner runner, HttpContext http, CancellationToken ct) =>
        runner.RunAsync<CloseAccountingPeriodHandler, AccountingPeriodView>(
            http,
            StatusCodes.Status200OK,
            (handler, token) => handler.HandleAsync(new CloseAccountingPeriodCommand(period), token),
            ct);

    private static async Task<Ok<CustomerListView>> ListCustomersAsync(
        string? search, ListCustomersHandler handler, CancellationToken ct, int page = 1, int pageSize = 50) =>
        TypedResults.Ok(await handler.HandleAsync(new ListCustomersQuery(search, page, pageSize), ct));

    private static async Task<Ok<CustomerListItem>> GetCustomerAsync(
        Guid id, GetCustomerHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetCustomerQuery(id), ct));

    private static async Task<Ok<AccountingCalendarView>> ListPeriodsAsync(
        ListAccountingPeriodsHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(ct));

    private static async Task<Ok<AccountingPeriodView>> GetPeriodAsync(
        string period, GetAccountingPeriodHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetAccountingPeriodQuery(period), ct));

    private static async Task<Ok<BalanceView>> GetBalanceAsync(
        Guid id, DateOnly? asOf, GetBalanceHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetBalanceQuery(id, asOf), ct));

    private static async Task<Ok<BalanceView>> GetBalanceByCodeAsync(
        string code, DateOnly? asOf, GetBalanceByCodeHandler handler, CancellationToken ct) =>
        TypedResults.Ok(await handler.HandleAsync(new GetBalanceByCodeQuery(code, asOf), ct));

    private static async Task<Ok<AccountStatementView>> GetEntriesAsync(
        Guid id, DateOnly? asOf, GetAccountEntriesHandler handler, CancellationToken ct, int page = 1, int pageSize = 50) =>
        TypedResults.Ok(await handler.HandleAsync(new GetAccountEntriesQuery(id, asOf, page, pageSize), ct));

    // date is required: without it, binding fails with 400 request.invalid.
    private static async Task<Ok<IReadOnlyList<AccountDayEntry>>> GetDayEntriesAsync(
        string code, DateOnly date, GetAccountDayEntriesHandler handler, CancellationToken ct, int page = 1, int pageSize = 50) =>
        TypedResults.Ok(await handler.HandleAsync(new GetAccountDayEntriesQuery(code, date, page, pageSize), ct));
}
