using System.Runtime.CompilerServices;

namespace Rask.Workbooks.Tests;

/// <summary>
///     The workbook tests run in an app whose zone is UTC, as a CI runner's is, so a cell given a UTC moment shows it as
///     written on every machine; a test about another zone names it, <c>AmbientClock.UseZone(budapest)</c>.
/// </summary>
internal static class UtcAppZone
{
    [ModuleInitializer]
    internal static void Pin() => AmbientClock.ConfiguredZone ??= TimeZoneInfo.Utc;
}
