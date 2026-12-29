using Microsoft.AspNetCore.Builder;

namespace CoreBanking.Hosting.Caching;

public static class NoStoreExtensions
{
    // The answers have balances, names and CPFs: no cache, the browser's included, may keep a copy.
    public static IApplicationBuilder UseNoStore(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";

            return next(context);
        });
}
