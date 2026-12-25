using System.Runtime.CompilerServices;

namespace Rask.Core.Live;

/// <summary>Makes the render in progress the work a static call reaches, once, as Rask.Core loads.</summary>
/// <remarks>
///     Once, in a module initializer, rather than from the render's constructor (the hot path) or with a first-wins
///     <c>??=</c>: the source reads the flow's render, not a host's, so there is one for the process and nothing swaps it.
/// </remarks>
internal static class AmbientSources
{
    // A library module initializer is the point: the source must be in place before any app code renders.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Init() => Ambient.FallbackServices = LiveRenderContext.RenderServices;
}
