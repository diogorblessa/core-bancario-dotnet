using System.Text;
using System.Text.Json;

using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Domain;

using Microsoft.AspNetCore.Diagnostics;

namespace CoreBanking.Reconciliation.Service.ErrorHandling;

// Turns the reconciliation's exceptions into ProblemDetails with a stable "code", like LedgerExceptionHandler.
internal sealed partial class ReconciliationExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<ReconciliationExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        (int Status, string Code, string Detail)? mapped = exception switch
        {
            StatementRejectedException rejected => (StatusCodes.Status422UnprocessableEntity, rejected.Code, rejected.Message),
            ReconciliationException reconciliation =>
                (StatusCodes.Status422UnprocessableEntity, reconciliation.Code, reconciliation.Message),

            // Thrown while the parser reads the file, by the strict UTF-8 decoder of the upload endpoint.
            DecoderFallbackException => (
                StatusCodes.Status422UnprocessableEntity,
                "statement.invalid_encoding",
                "The statement file must be encoded as UTF-8."),

            // "Statement" becomes "statement.not_found", like the ledger's NotFoundException.
            NotFoundException notFound => (
                StatusCodes.Status404NotFound,
                $"{JsonNamingPolicy.SnakeCaseLower.ConvertName(notFound.Resource)}.not_found",
                notFound.Message),

            // A missing or unreadable form field, such as a date that does not parse. Inside the API, the ledger's
            // handler answered these; now this service is the only handler.
            BadHttpRequestException badRequest => (badRequest.StatusCode, "request.invalid", badRequest.Message),
            _ => null,
        };

        if (mapped is not { } error)
        {
            return false;
        }

        LogRejected(logger, error.Status, error.Code);

        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = error.Status,
                Detail = error.Detail,
                Extensions = { ["code"] = error.Code },
            },
        };

        // The first invalid lines and the total, so the bank can fix the file in few passes.
        if (exception is StatementRejectedException { Errors.Count: > 0 } invalid)
        {
            context.ProblemDetails.Extensions["errors"] = invalid.Errors.Select(e => new { line = e.LineNumber, code = e.Code });
            context.ProblemDetails.Extensions["invalidLineCount"] = invalid.InvalidLineCount;
        }

        httpContext.Response.StatusCode = error.Status;

        return await problemDetails.TryWriteAsync(context);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request rejected with {StatusCode} {ErrorCode}")]
    private static partial void LogRejected(ILogger logger, int statusCode, string errorCode);
}
