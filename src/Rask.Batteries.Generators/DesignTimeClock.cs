namespace Rask.Batteries.Generators;

/// <summary>
/// What the app's code says of its clock, for the design-time factory to tell <c>AddRask</c> as the host would: the zone
/// it names, or null; and how it stores moments.
/// </summary>
/// <param name="Zone">The zone's id, or null where the code names none the generator can read.</param>
/// <param name="StoredTimes">How the app stores moments.</param>
internal sealed record DesignTimeClock(string? Zone, DesignTimeStoredTimes StoredTimes);
