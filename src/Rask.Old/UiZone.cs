namespace Rask.Old;

/// <summary>
///     Where a Ui control turns time local and back. A model holds every moment in UTC; a person reads and types it on
///     the clocks of <see cref="Clock.Zone" />, so a control shows the bound value through <see cref="Shown(DateTime)" />
///     and writes what was typed through <see cref="Held(DateTime)" /> — by the one rule <c>FromLocal</c> follows.
/// </summary>
internal static class UiZone
{
    /// <summary>A UTC moment (an unspecified one is UTC too) as the clocks of <see cref="Clock.Zone" /> show it.</summary>
    internal static DateTime Shown(DateTime utc) => utc == default ? default : WallClock.ToWall(utc, Clock.Zone);

    /// <inheritdoc cref="Shown(DateTime)" />
    internal static DateTime? Shown(DateTime? utc) => utc is { } given ? Shown(given) : null;

    /// <summary>An instant as the clocks of <see cref="Clock.Zone" /> show it.</summary>
    internal static DateTime Shown(DateTimeOffset instant) => Shown(instant.UtcDateTime);

    /// <summary>A wall-clock time of <see cref="Clock.Zone" />, as typed, made the UTC moment it names.</summary>
    internal static DateTime Held(DateTime wall) =>
        wall == default ? default : WallClock.ToUtc(DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), Clock.Zone);

    /// <inheritdoc cref="Held(DateTime)" />
    internal static DateTime? Held(DateTime? wall) => wall is { } given ? Held(given) : null;
}
