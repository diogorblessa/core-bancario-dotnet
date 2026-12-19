using System.Text;

using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Domain;

using Microsoft.AspNetCore.Diagnostics;

namespace CoreBanking.Api.ErrorHandling;

// Turns the reconciliation's exceptions into ProblemDetails with a stable "code", like LedgerExceptionHandler.
internal sealed partial class ReconciliationExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<ReconciliationExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        (string Code, string Detail)? mapped = exception switch
        {
            StatementRejectedException rejected => (rejected.Code, rejected.Message),
            ReconciliationException reconciliation => (reconciliation.Code, reconciliation.Message),

            // Thrown while the parser reads the file, by the strict UTF-8 decoder of the upload endpoint.
            DecoderFallbackException => ("statement.invalid_encoding", "The statement file must be encoded as UTF-8."),
            _ => null,
        };

        if (mapped is not { } error)
        {
            return false;
        }

        LogRejected(logger, error.Code);

        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = StatusCodes.Status422UnprocessableEntity,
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

        httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;

        return await problemDetails.TryWriteAsync(context);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request rejected with 422 {ErrorCode}")]
    private static partial void LogRejected(ILogger logger, string errorCode);
}
