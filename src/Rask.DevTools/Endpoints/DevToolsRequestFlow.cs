using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Diagnostics.DevTools;

namespace Rask.DevTools.Endpoints;

/// <summary>
///     Puts the host's probe into the flow of each request it serves, so what the request runs — its page's render, the
///     live session its socket carries, the work either starts — reports into this host's devtools and no other's.
/// </summary>
/// <remarks>
///     A startup filter's middleware is the pipeline's first, ahead of anything <c>Program.cs</c> adds. Before the
///     endpoints are mapped, outside Development and once the host is stopping, the flow carries no probe.
/// </remarks>
internal static class DevToolsRequestFlow
{
    /// <summary>Registers the middleware, once however often the devtools attach.</summary>
    public static void Register(IServiceCollection services) =>
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, Startup>());

    private sealed class Startup(DevToolsServerEndpoints endpoints) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(rest => context => Carry(endpoints, rest, context));
            next(app);
        };

        // Async, so the probe set here is the request's alone: it reverts when the request's pipeline returns.
        private static async Task Carry(DevToolsServerEndpoints endpoints, RequestDelegate rest, HttpContext context)
        {
            RaskDevToolsHook.Probe = endpoints.Installed;
            await rest(context).ConfigureAwait(false);
        }
    }
}
