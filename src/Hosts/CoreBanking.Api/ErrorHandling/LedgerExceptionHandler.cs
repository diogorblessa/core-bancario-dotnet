using System.Text.Json;

using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;

using Microsoft.AspNetCore.Diagnostics;

namespace CoreBanking.Api.ErrorHandling;

// Turns the ledger's exceptions into ProblemDetails (RFC 9457) with a stable "code" in the extensions.
// Any other exception is left to the default handler, which answers 500.
internal sealed partial class LedgerExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<LedgerExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        (int Status, string Code)? mapped = exception switch
        {
            DomainException domain => (StatusCodes.Status422UnprocessableEntity, domain.Code),

            // "JournalEntry" becomes "journal_entry.not_found", in the same style as the domain codes.
            NotFoundException notFound =>
                (StatusCodes.Status404NotFound, $"{JsonNamingPolicy.SnakeCaseLower.ConvertName(notFound.Resource)}.not_found"),

            // Only reaches here after IdempotentExecutor used up its attempts.
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "concurrency.conflict"),

            // A request without a Content-Type. A wrong one is rejected earlier, by routing (see Program.cs).
            BadHttpRequestException { StatusCode: StatusCodes.Status415UnsupportedMediaType } =>
                (StatusCodes.Status415UnsupportedMediaType, "request.unsupported_media_type"),

            // Malformed JSON, an invalid date or a number out of range.
            BadHttpRequestException badRequest => (badRequest.StatusCode, "request.invalid"),
            _ => null,
        };

        if (mapped is not { } error)
        {
            return false;
        }

        // A conflict that survived every retry is worth a look; the other rejections are the client's mistake.
        var level = error.Status == StatusCodes.Status409Conflict ? LogLevel.Warning : LogLevel.Information;
        LogRejected(logger, level, error.Status, error.Code, httpContext.Features.Get<IdempotencyRequest>()?.Key);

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

    // The operation's logging scope is already closed here, so the idempotency key is logged with the message.
    [LoggerMessage(Message = "Request rejected with {StatusCode} {ErrorCode} (idempotency key {IdempotencyKey})")]
    private static partial void LogRejected(
        ILogger logger, LogLevel level, int statusCode, string errorCode, string? idempotencyKey);
}
