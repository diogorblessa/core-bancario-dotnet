namespace CoreBanking.Api.Idempotency;

// The response of a write, as saved with its key. The first response and every replay write the same text.
public sealed record IdempotentResponse(int StatusCode, string Body, bool Replayed) : IResult
{
    public const string ReplayedHeader = "Idempotent-Replayed";

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = StatusCode;

        if (Replayed)
        {
            httpContext.Response.Headers[ReplayedHeader] = "true";
        }

        // 204 No Content has no body.
        if (Body.Length > 0)
        {
            httpContext.Response.ContentType = "application/json; charset=utf-8";
            await httpContext.Response.WriteAsync(Body, httpContext.RequestAborted);
        }
    }
}
