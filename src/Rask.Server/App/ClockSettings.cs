using Microsoft.Extensions.Configuration;

namespace Rask;

/// <summary>
///     The app's clock as appsettings.json says it, under <c>Rask</c>: <c>"TimeZone": "Europe/Budapest"</c> and
///     <c>"StoredTimes": "Local"</c> — what a RaskApp reads where its code names neither.
/// </summary>
internal static class ClockSettings
{
    /// <summary>The key of the app's zone, an IANA id.</summary>
    internal const string TimeZone = StoredTimesSetting.TimeZoneKey;

    /// <summary>The key of how the database keeps moments, <c>Local</c> or <c>Utc</c>.</summary>
    internal const string StoredTimes = StoredTimesSetting.StoredTimesKey;

    /// <summary>How <paramref name="configuration" /> says the database keeps moments, or null where it says nothing.</summary>
    /// <exception cref="InvalidOperationException">The setting is neither <c>Local</c> nor <c>Utc</c>.</exception>
    internal static global::Rask.StoredTimes? StoredTimesOf(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return StoredTimesSetting.Parse(configuration[StoredTimes]);
    }
}
