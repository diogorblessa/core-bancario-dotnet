using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Hosting.Auth;

// Puts who is calling in the log lines written by the route: the user (sub) and the client application (azp). The answer
// itself, refusals included, is logged by RequestLogMiddleware.
// For a machine, both are the client itself: sub is the service account's id.
internal sealed class UserLogScopeMiddleware(RequestDelegate next, ILogger<UserLogScopeMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);

            return;
        }

        using (logger.BeginScope(
            "UserId:{UserId} ClientId:{ClientId}", context.User.FindFirst("sub")?.Value, context.User.FindFirst("azp")?.Value))
        {
            await next(context);
        }
    }
}

public static class UserLogScopeExtensions
{
    // After UseAuthentication, which reads the user from the token.
    public static IApplicationBuilder UseUserLogScope(this IApplicationBuilder app) =>
        app.UseMiddleware<UserLogScopeMiddleware>();
}
