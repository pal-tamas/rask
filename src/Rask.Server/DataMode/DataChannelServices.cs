using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Server.DataMode;

/// <summary>The data channel's services, and the seam a frozen call site registers its handler through.</summary>
internal static class DataChannelServices
{
    /// <summary>The channel, its calls and its replay memory. Safe to call more than once.</summary>
    internal static void AddDataChannel(IServiceCollection services)
    {
        services.TryAddSingleton(static sp => new DataCalls(sp.GetServices<DataCallRegistration>()));
        services.TryAddSingleton(static _ => new DataReplayCache());
        services.TryAddSingleton<DataChannel>();
    }

    /// <summary>
    ///     Registers the call <paramref name="op" />: what a page's <c>call</c> or <c>query</c> naming it runs. Internal:
    ///     the frozen call sites register here; an app never names a call.
    /// </summary>
    internal static IServiceCollection AddDataCall(
        this IServiceCollection services, string op, DataCallKind kind, DataCallHandler handler)
    {
        services.AddSingleton(new DataCallRegistration(op, kind, handler));
        return services;
    }
}
