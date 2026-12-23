using System.Text.Json;

using CoreBanking.Api.Idempotency;
using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain;
using CoreBanking.Ledger.Contracts.Postings;

using Microsoft.AspNetCore.Diagnostics;

namespace CoreBanking.Api.ErrorHandling;

// The credit module's exceptions as ProblemDetails, in the same format as LedgerExceptionHandler. Anything else is left
// to the next handler.
internal sealed partial class CreditExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<CreditExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        (int Status, string Code)? mapped = exception switch
        {
            CreditException credit => (StatusCodes.Status422UnprocessableEntity, credit.Code),

            // The ledger's own code, the same one the client would get posting to the ledger directly.
            LedgerRejectedException rejected => (StatusCodes.Status422UnprocessableEntity, rejected.Code),

            // "Loan" becomes "loan.not_found".
            NotFoundException notFound =>
                (StatusCodes.Status404NotFound, $"{JsonNamingPolicy.SnakeCaseLower.ConvertName(notFound.Resource)}.not_found"),

            // Two writes to the same contract at once; the credit handlers do not retry.
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "concurrency.conflict"),
            _ => null,
        };

        if (mapped is not { } error)
        {
            return false;
        }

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

    [LoggerMessage(Message = "Request rejected with {StatusCode} {ErrorCode} (idempotency key {IdempotencyKey})")]
    private static partial void LogRejected(
        ILogger logger, LogLevel level, int statusCode, string errorCode, string? idempotencyKey);
}
