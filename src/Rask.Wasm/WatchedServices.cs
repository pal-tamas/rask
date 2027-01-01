using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;

namespace Rask.Wasm;

/// <summary>
///     The services one prerendered page is drawn with, noting those it asks for: what the app's own services hold, and what the framework's say of the reader, is
///     another thing in the browser than at the publish, so a page that asks for one is not finished as it is written.
/// </summary>
internal sealed class WatchedServices(IServiceProvider services) : ISupportRequiredService, IKeyedServiceProvider, IServiceProviderIsService
{
    // The same for every reader and for as long as the page stands. What is not named here counts: a service nobody thought of is the app's.
    private static readonly HashSet<Type> Alike =
    [
        typeof(RouteState), typeof(Navigator), typeof(RaskDocumentDefaults), typeof(IToaster), typeof(IServiceProvider), typeof(IServiceScopeFactory),
        typeof(IAppLanguageSource), typeof(IServiceProviderIsService), typeof(IServiceProviderIsKeyedService), typeof(Core.Globalization.RaskCultureOptions),
        // The language: where it is the reader's and not the address's, the page is live for that (WasmPrerender.WhyLive).
        typeof(Core.Globalization.IRaskCulture), typeof(Core.Querying.LiveQueryTable),
    ];

    /// <summary>The first service asked for that is the app's, or knows who is looking.</summary>
    internal Type? Asked { get; private set; }

    public object? GetService(Type serviceType)
    {
        if (serviceType == typeof(IServiceProvider))
        {
            return this;
        }

        var service = services.GetService(serviceType);
        return service is null ? null : Noted(serviceType, service);
    }

    public object GetRequiredService(Type serviceType) => serviceType == typeof(IServiceProvider) ? this : Noted(serviceType, services.GetRequiredService(serviceType));

    public object? GetKeyedService(Type serviceType, object? serviceKey) =>
        ((IKeyedServiceProvider)services).GetKeyedService(serviceType, serviceKey) is { } service ? Noted(serviceType, service) : null;

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) => Noted(serviceType, ((IKeyedServiceProvider)services).GetRequiredKeyedService(serviceType, serviceKey));

    public bool IsService(Type serviceType) => services.GetService<IServiceProviderIsService>()?.IsService(serviceType) == true;

    private object Noted(Type type, object service)
    {
        // Of several, none is nothing: a page that asks who else would add to it is told nobody.
        if (!Alike.Contains(type) && service is not Array { Length: 0 })
        {
            Asked ??= type;
        }

        return service;
    }
}
