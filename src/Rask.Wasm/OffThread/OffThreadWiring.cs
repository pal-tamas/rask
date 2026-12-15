using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Cqrs;

namespace Rask.Wasm;

// Points the app's [OffThread] calls at a worker, on a page in a browser. Anywhere else — the build's prerender pass,
// this package's own tests — there is no worker, and the methods run where they are called, as they always did.
//
// The interceptor at each call site reads RemoteContractRegistry.OffThread when it is called, so the worker is reached
// from the first page on, before the container (or any hosted service) exists.
internal static class OffThreadWiring
{
    internal static void Add(IServiceCollection services, OffThreadOptions options)
    {
        if (!OperatingSystem.IsBrowser() || WasmPrerender.RequestedOutput is { Length: > 0 })
        {
            return;
        }

        var dispatch = RemoteContractRegistry.OffThread as OffThreadDispatch
                       ?? new OffThreadDispatch(BrowserOffThreadChannel.Instance, OffThreadDispatch.DefaultGrace);
        RemoteContractRegistry.OffThread = dispatch;

        if (options.Warm)
        {
            services.AddHostedService(_ => new Warming(dispatch));
        }
    }

    // Started with the app's other hosted services, after the first page is on screen: a starting runtime competes with
    // the page's for the network and the cores, and the first paint must not wait behind it.
    private sealed class Warming(OffThreadDispatch dispatch) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            dispatch.Channel.Warm();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
