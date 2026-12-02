using Microsoft.Extensions.Configuration;

namespace Rask;

/// <summary>
///     The app's clock as appsettings.json says it, under <c>Rask</c>: <c>"TimeZone": "Europe/Budapest"</c> and
///     <c>"StoredTimes": "Local"</c> — what a RaskApp reads where its code names neither.
/// </summary>
internal static class ClockSettings
{
    /// <summary>The key of the app's zone, an IANA id.</summary>
    internal const string TimeZone = "Rask:TimeZone";

    /// <summary>The key of how the database keeps moments, <c>Local</c> or <c>Utc</c>.</summary>
    internal const string StoredTimes = "Rask:StoredTimes";

    /// <summary>How <paramref name="configuration" /> says the database keeps moments, or null where it says nothing.</summary>
    /// <exception cref="InvalidOperationException">The setting is neither <c>Local</c> nor <c>Utc</c>.</exception>
    internal static global::Rask.StoredTimes? StoredTimesOf(IConfiguration configuration)
    {
        if (configuration[StoredTimes] is not { Length: > 0 } text)
        {
            return null;
        }

        return Enum.TryParse<global::Rask.StoredTimes>(text, ignoreCase: true, out var stored) && Enum.IsDefined(stored)
            ? stored
            : throw new InvalidOperationException(
                $"{StoredTimes} is '{text}', and a database keeps moments as \"Local\" (the wall clock of Rask:TimeZone) "
                + "or \"Utc\" (the instant).");
    }
}
