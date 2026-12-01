using System.Security.Cryptography;
using System.Text;

using CoreBanking.Ledger.Application.Idempotency;

namespace CoreBanking.Api.Idempotency;

// Runs on every write route. Checks the Idempotency-Key header and hashes the request. The lookup and the
// saving of the response happen later, in HandlerRunner, inside each attempt's transaction.
internal sealed class IdempotencyFilter : IEndpointFilter
{
    public const string KeyHeader = "Idempotency-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        var key = request.Headers[KeyHeader].ToString();

        if (string.IsNullOrWhiteSpace(key))
        {
            return BadRequest("idempotency.key_required", $"Header {KeyHeader} is required.");
        }

        if (key.Length > IdempotencyRecord.MaxKeyLength)
        {
            return BadRequest(
                "idempotency.invalid_key", $"Header {KeyHeader} must have at most {IdempotencyRecord.MaxKeyLength} characters.");
        }

        context.HttpContext.Features.Set(new IdempotencyRequest(key, await HashAsync(request)));

        return await next(context);
    }

    // SHA-256 of "{method} {path}\n{body}". The path as sent, not the route template: reversing two different
    // entries with the same key must be a mismatch, not a replay.
    private static async Task<string> HashAsync(HttpRequest request)
    {
        // Model binding has already read the body. Program.cs enables buffering, so it can be read again.
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync(request.HttpContext.RequestAborted);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{request.Method} {request.Path}\n{body}")));
    }

    private static IResult BadRequest(string code, string detail) =>
        TypedResults.Problem(
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
