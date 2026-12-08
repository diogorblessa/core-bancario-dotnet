using System.Text.Json;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;

using Microsoft.AspNetCore.Diagnostics;

namespace CoreBanking.Api.ErrorHandling;

// Turns the ledger's exceptions into ProblemDetails (RFC 9457) with a stable "code" in the extensions.
// Any other exception is left to the default handler, which answers 500.
internal sealed class LedgerExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        (int Status, string Code)? mapped = exception switch
        {
            DomainException domain => (StatusCodes.Status422UnprocessableEntity, domain.Code),

            // "JournalEntry" becomes "journal_entry.not_found", in the same style as the domain codes.
            NotFoundException notFound =>
                (StatusCodes.Status404NotFound, $"{JsonNamingPolicy.SnakeCaseLower.ConvertName(notFound.Resource)}.not_found"),

            // Only reaches here after HandlerRunner used up its attempts.
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "concurrency.conflict"),

            // Malformed JSON, an invalid date or a number out of range: usually 400, or 415 for a wrong content type.
            BadHttpRequestException badRequest => (badRequest.StatusCode, "request.invalid"),
            _ => null,
        };

        if (mapped is not { } error)
        {
            return false;
        }

        httpContext.Response.StatusCode = error.Status;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = error.Status,
                Detail = exception.Message,
                Extensions = { ["code"] = error.Code },
            },
        });
    }
}
