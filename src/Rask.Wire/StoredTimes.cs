namespace Rask;

/// <summary>
///     How the app's database keeps its moments: as the UTC instant (where nothing says otherwise), or as the wall clock of the app's
///     zone — <c>AddRask(timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local)</c>, or
///     <c>c.StoredTimes = StoredTimes.Local</c> on a RaskApp.
/// </summary>
/// <remarks>
///     <para>
///         Only the database changes. In code a moment is the UTC instant either way: <see cref="Clock.Now" /> is UTC, and
///         a moment is shown and typed in through <see cref="Clock.Zone" />. With <see cref="Local" />, each moment column
///         is written as the wall-clock time the instant shows in the app's zone, and read back as the instant that wall
///         time names.
///     </para>
///     <para>
///         A <c>Timestamp</c> — an entity's <c>CreatedAt</c>, <c>UpdatedAt</c> and <c>ArchivedAt</c>, and every time in
///         Rask's own tables — is the UTC instant under both: Rask always wrote them so. On PostgreSQL a moment is a
///         <c>timestamptz</c> under <see cref="Utc" /> and a <c>timestamp without time zone</c> under <see cref="Local" />.
///     </para>
/// </remarks>
public enum StoredTimes
{
    /// <summary>
    ///     Each moment column holds the UTC instant: every instant kept apart, the hour the clock shows twice in autumn
    ///     included. What an app that says nothing keeps, as every app did before the choice existed.
    /// </summary>
    Utc,

    /// <summary>
    ///     Each moment column holds the wall clock of the app's zone (<c>AddRask(timeZone: …)</c>), as a database that
    ///     other programs write, or that kept its times so before, holds it — so it needs no rewrite. The hour the clock
    ///     shows twice in autumn reads back as its first occurrence. Needs the app's zone named. What <c>rask new</c>
    ///     writes into a new app's appsettings.json (<c>"StoredTimes": "Local"</c>).
    /// </summary>
    Local,
}
