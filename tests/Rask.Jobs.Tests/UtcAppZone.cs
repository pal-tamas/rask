using System.Runtime.CompilerServices;

namespace Rask.Background.Tests;

/// <summary>
///     The jobs' tests run in an app whose zone is UTC, as a CI runner's is, so a calendar schedule — read in the app's
///     zone — falls where it says on every machine; a test about another zone names it, <c>AmbientClock.UseZone(…)</c>.
/// </summary>
internal static class UtcAppZone
{
    [ModuleInitializer]
    internal static void Pin() => AmbientClock.ConfiguredZone ??= TimeZoneInfo.Utc;
}
