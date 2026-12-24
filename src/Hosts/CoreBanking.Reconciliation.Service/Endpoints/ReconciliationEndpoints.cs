using System.Text;

using CoreBanking.Hosting.Auth;
using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Infrastructure.Persistence;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace CoreBanking.Reconciliation.Service.Endpoints;

// Errors are exceptions, turned into ProblemDetails by ReconciliationExceptionHandler.
public static class ReconciliationEndpoints
{
    // A day of statement lines is far smaller. Kestrel answers 413 as soon as the body passes this size.
    private const long MaxStatementSize = 5 * 1024 * 1024;

    // Bytes that are not UTF-8 (a file saved as Latin-1) throw DecoderFallbackException instead of becoming '?'.
    // With a preamble, the reader skips a UTF-8 BOM if the file has one.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder app)
    {
        // No Idempotency-Key: sending the same date again replaces its statement, so a retry is already harmless.
        // No antiforgery: it protects forms posted by a browser with a session cookie, and this API has neither.
        app.MapPost("/statements", UploadStatementAsync)
            .RequireAuthorization(CoreBankingPolicies.Write)
            .WithMetadata(new RequestSizeLimitAttribute(MaxStatementSize))
            .DisableAntiforgery()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        app.MapGet("/reconciliations", GetReconciliationAsync)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    // Answers with the reconciliation of the date (summary and first page), so the bank sees the result of its upload
    // right away.
    private static async Task<Ok<ReconciliationView>> UploadStatementAsync(
        [FromForm] DateOnly date,
        IFormFile file,
        ReconciliationDbContext db,
        IngestStatementHandler handler,
        GetReconciliationHandler reconciliation,
        CancellationToken ct)
    {
        // Replacing the statement and its results deletes rows before saving new ones, and the lock of the date lasts
        // until the commit: all of it happens in this transaction, or none of it.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        using var csv = new StreamReader(file.OpenReadStream(), StrictUtf8, detectEncodingFromByteOrderMarks: false);
        await handler.HandleAsync(new IngestStatementCommand(date, csv), ct);
        var view = await reconciliation.HandleAsync(date, [], 1, Paging.DefaultPageSize, ct);
        await transaction.CommitAsync(ct);

        return TypedResults.Ok(view);
    }

    private static async Task<Ok<ReconciliationView>> GetReconciliationAsync(
        [FromQuery] DateOnly date,
        GetReconciliationHandler handler,
        CancellationToken ct,
        [FromQuery(Name = "status")] ReconciliationStatus[]? status = null,
        int page = 1,
        int pageSize = Paging.DefaultPageSize)
    {
        // The binding refuses an unknown name, but turns any number into a status.
        if (status?.All(Enum.IsDefined) == false)
        {
            throw new BadHttpRequestException("The status is not one of the known values.");
        }

        return TypedResults.Ok(await handler.HandleAsync(date, status ?? [], page, pageSize, ct));
    }
}
