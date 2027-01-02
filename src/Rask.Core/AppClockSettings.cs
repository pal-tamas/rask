namespace Rask.Core;

/// <summary>What an app says of its clock: the zone it names, and how its database keeps moments — each null where it says nothing.</summary>
/// <param name="TimeZone">The app's zone, an IANA id.</param>
/// <param name="StoredTimes">How the app's database keeps moments.</param>
/// <param name="Language">The app's first language, whose home region keeps its zone where it names none.</param>
internal readonly record struct AppClockSettings(string? TimeZone, StoredTimes? StoredTimes, string? Language = null);
