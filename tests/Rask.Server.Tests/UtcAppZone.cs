using System.Runtime.CompilerServices;

namespace Rask.Server.Tests;

/// <summary>
///     The server's tests run in an app whose zone is UTC, as a CI runner's is, so a page they render shows a moment as it
///     is written on every machine — whatever language a host beside it names (a host naming "hu" keeps its home region's
///     zone, Budapest, where nothing names one). The tests of the app's zone itself (<c>AppZoneCollection</c>) put it
///     aside while they run.
/// </summary>
internal static class UtcAppZone
{
    [ModuleInitializer]
    internal static void Pin() => AmbientClock.ConfiguredZone ??= TimeZoneInfo.Utc;
}
