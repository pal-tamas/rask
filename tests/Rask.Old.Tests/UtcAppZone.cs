using System.Runtime.CompilerServices;

namespace Rask.OldTests;

/// <summary>
///     The kit's tests run in an app whose zone is UTC, as a CI runner's is, so a moment they hold (always UTC) is shown as
///     it is written on every machine; a test about another zone names it, <c>Clock.Fake(at, zone: budapest)</c>.
/// </summary>
internal static class UtcAppZone
{
    [ModuleInitializer]
    internal static void Pin() => AmbientClock.ConfiguredZone ??= TimeZoneInfo.Utc;
}
