namespace Rask;

/// <summary>
///     How the app's configuration says it keeps moments, under <c>Rask</c>: <c>"StoredTimes": "Local"</c> beside
///     <c>"TimeZone": "Europe/Budapest"</c> — read by a RaskApp where its code chooses neither, and by the app's tests the
///     same way.
/// </summary>
internal static class StoredTimesSetting
{
    /// <summary>The key of the app's zone, an IANA id.</summary>
    internal const string TimeZoneKey = "Rask:TimeZone";

    /// <summary>The key of how the database keeps moments, <c>Local</c> or <c>Utc</c>.</summary>
    internal const string StoredTimesKey = "Rask:StoredTimes";

    /// <summary>What <paramref name="text" /> says of how the database keeps moments, or null where it says nothing.</summary>
    /// <param name="text">The setting's value, as configured.</param>
    /// <exception cref="InvalidOperationException">The setting is neither <c>Local</c> nor <c>Utc</c>.</exception>
    internal static StoredTimes? Parse(string? text)
    {
        if (text is not { Length: > 0 })
        {
            return null;
        }

        return Enum.TryParse<StoredTimes>(text, ignoreCase: true, out var stored) && Enum.IsDefined(stored)
            ? stored
            : throw new InvalidOperationException(
                $"{StoredTimesKey} is '{text}', and a database keeps moments as \"Local\" (the wall clock of {TimeZoneKey}) "
                + "or \"Utc\" (the instant).");
    }
}
