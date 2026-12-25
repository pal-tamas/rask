namespace Rask.Wire.Tests;

/// <summary>
///     What this test assembly has instead of Rask.Core's render in progress and Rask.Server's request in progress: the
///     work its flow says is rendering or being requested, read through the fallback sources, installed once as the
///     assembly loads — as those assemblies install their own.
/// </summary>
internal static class WorkInProgress
{
    private static readonly AsyncLocal<IServiceProvider?> Rendering = new();
    private static readonly AsyncLocal<IServiceProvider?> Requesting = new();

    /// <summary>Makes <paramref name="services" /> this flow's render in progress until the scope is disposed.</summary>
    internal static IDisposable Render(IServiceProvider services) => Use(Rendering, services);

    /// <summary>Makes <paramref name="services" /> this flow's request in progress until the scope is disposed.</summary>
    internal static IDisposable Request(IServiceProvider services) => Use(Requesting, services);

    private static IDisposable Use(AsyncLocal<IServiceProvider?> slot, IServiceProvider services)
    {
        var previous = slot.Value;
        slot.Value = services;
        return new Restore(slot, previous);
    }

    private sealed class Restore(AsyncLocal<IServiceProvider?> slot, IServiceProvider? previous) : IDisposable
    {
        public void Dispose() => slot.Value = previous;
    }

#pragma warning disable CA2255 // the test assembly stands in for Rask.Core and Rask.Server, which install theirs the same way
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void Install()
    {
        Ambient.FallbackServices = static () => Rendering.Value;
        Ambient.RequestServices = static () => Requesting.Value;
    }
}
