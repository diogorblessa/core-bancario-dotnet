using CoreBanking.Api.Idempotency;
using CoreBanking.Api.Requests;
using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Hosting.Auth;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CoreBanking.Api.Endpoints;

// The writes go straight to the credit handlers, not through HandlerRunner: each one posts to the ledger in the
// ledger's own transaction, so it cannot run inside another. A pending answer (202) means the ledger did not answer in
// time and the resender will finish the operation. Errors are turned into ProblemDetails by CreditExceptionHandler.
public static class CreditEndpoints
{
    public static IEndpointRouteBuilder MapCreditEndpoints(this IEndpointRouteBuilder app)
    {
        // Both writes read a body and look up a customer or a contract, so they share every error.
        var writes = app.MapGroup("/loans")
            .RequireAuthorization(CoreBankingPolicies.Write)
            .RequireIdempotencyKey()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        writes.MapPost(string.Empty, GrantAsync);
        writes.MapPost("/{id:guid}/payments", PayAsync);
        app.MapGet("/loans", GetLoansAsync)
            .RequireAuthorization(CoreBankingPolicies.ReadCustomerDocuments)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    // The key and the hash are saved with the contract: a repeat returns that contract in its current state.
    private static async Task<Results<Created<LoanView>, Accepted<LoanView>>> GrantAsync(
        GrantLoanRequest request, GrantLoanHandler handler, HttpContext http, CancellationToken ct)
    {
        var idempotency = http.Features.GetRequiredFeature<IdempotencyRequest>();
        var command = new GrantLoanCommand(
            idempotency.Key,
            idempotency.RequestHash,
            request.CustomerId,
            request.Principal,
            request.GrantDate,
            request.Installments ?? []);

        var loan = await handler.HandleAsync(command, ct);

        // No Location header: there is no GET route for a single contract.
        return loan.Status == LoanStatus.PendingGrant
            ? TypedResults.Accepted((string?)null, loan)
            : TypedResults.Created((string?)null, loan);
    }

    // The header is required, as on every write, but a payment is recognized by its installment: a repeat with any key
    // returns the current state.
    private static async Task<Results<Ok<LoanView>, Accepted<LoanView>>> PayAsync(
        Guid id, PayInstallmentRequest request, PayInstallmentHandler handler, CancellationToken ct)
    {
        var loan = await handler.HandleAsync(
            new PayInstallmentCommand(id, request.Number, request.Amount, request.PaymentDate), ct);

        return loan.Installments.Single(i => i.Number == request.Number).Status == InstallmentStatus.Paid
            ? TypedResults.Ok(loan)
            : TypedResults.Accepted((string?)null, loan);
    }

    // asOf is required: without it, binding fails with 400 request.invalid.
    private static async Task<Ok<IReadOnlyList<LoanPositionView>>> GetLoansAsync(
        DateOnly asOf, GetLoansHandler handler, CancellationToken ct, int page = 1, int pageSize = 50) =>
        TypedResults.Ok(await handler.HandleAsync(new GetLoansQuery(asOf, page, pageSize), ct));
}
