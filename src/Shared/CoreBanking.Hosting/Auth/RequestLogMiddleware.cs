using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Hosting.Auth;

// One line for each authenticated request, whatever the answer: who asked (sub and azp), for what and the status. The
// reads and the refusals log nothing else that says who it was. The query string stays out, because the customer search
// may carry a CPF. An anonymous request has no one to name.
internal sealed partial class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        finally
        {
            // Also when a download breaks halfway: part of the file has left.
            if (context.User.Identity?.IsAuthenticated == true)
            {
                LogAnswered(
                    context.Request.Method,
                    context.Request.Path,
                    context.Response.StatusCode,
                    context.User.FindFirst("sub")?.Value,
                    context.User.FindFirst("azp")?.Value);
            }
        }
    }

    [LoggerMessage(
        LogLevel.Information, "{Method} {Path} answered {StatusCode} to user {UserId} through client {ClientId}")]
    private partial void LogAnswered(string method, string path, int statusCode, string? userId, string? clientId);
}

public static class RequestLogExtensions
{
    // Before UseExceptionHandler, so the status is the one the client receives.
    public static IApplicationBuilder UseRequestLog(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestLogMiddleware>();
}
