using System.Text;

using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Infrastructure.Persistence;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace CoreBanking.Api.Endpoints;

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
            .WithMetadata(new RequestSizeLimitAttribute(MaxStatementSize))
            .DisableAntiforgery();

        return app;
    }

    private static async Task<Accepted> UploadStatementAsync(
        [FromForm] DateOnly date,
        IFormFile file,
        ReconciliationDbContext db,
        IngestStatementHandler handler,
        CancellationToken ct)
    {
        // Replacing deletes the old lines before saving the new ones: both happen in this transaction, or neither.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        using var csv = new StreamReader(file.OpenReadStream(), StrictUtf8, detectEncodingFromByteOrderMarks: false);
        await handler.HandleAsync(new IngestStatementCommand(date, csv), ct);
        await transaction.CommitAsync(ct);

        return TypedResults.Accepted((string?)null);
    }
}
