using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Hosting;

public static class PathBaseExtensions
{
    // The prefix under which a proxy publishes this API without stripping it, such as /api/ledger. Empty: the routes stay
    // at the root. First in the pipeline, so everything after it sees the path without the prefix.
    public static WebApplication UseConfiguredPathBase(this WebApplication app)
    {
        var pathBase = app.Configuration["PathBase"];

        if (!string.IsNullOrEmpty(pathBase))
        {
            app.UsePathBase(pathBase);

            // Without this call, WebApplication matches the route before anything here runs, with the prefix still on.
            app.UseRouting();
        }

        return app;
    }
}
