using System.Runtime.CompilerServices;

namespace Rask.Wasm.Tests;

/// <summary>
///     The browser host's tests run in an app whose zone is UTC, as a CI runner's is, so a page they render shows a moment
///     as it is written on every machine — whatever language a builder beside it names ("hu" keeps its home region's zone,
///     Budapest, where nothing names one). The tests of the app's zone itself (<c>AppZoneTests</c>) put it aside.
/// </summary>
internal static class UtcAppZone
{
    [ModuleInitializer]
    internal static void Pin() => AmbientClock.ConfiguredZone ??= TimeZoneInfo.Utc;
}
