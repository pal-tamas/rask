using Microsoft.Extensions.DependencyInjection;
using Rask.Dashboard.Panels;

namespace Rask;

/// <summary>
/// What each always-on battery tells the dashboard's system page about its configuration: nothing missing, or the
/// setting it waits on before it does its work.
/// </summary>
internal static class BatteryStatuses
{
    /// <summary>
    /// Reports <paramref name="battery"/>, read from the built container the first time the page asks: what
    /// <paramref name="missing"/> answers is what it waits on, or null when it is configured.
    /// </summary>
    internal static void Add(IServiceCollection services, string battery, Func<IServiceProvider, string?> missing) =>
        services.AddSingleton(sp => new BatteryStatus(battery, missing(sp)));
}
