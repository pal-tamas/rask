namespace Rask.Testing;

public static partial class Test
{
    /// <summary>
    ///     Keeps moments as <paramref name="stored" /> says — the wall clock of <paramref name="zone" />, or the UTC instant —
    ///     for this test until the returned scope is disposed, whatever the app chose:
    ///     <c>using var local = Test.StoredTimes(StoredTimes.Local, budapest);</c>
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A test needs it only for the mode its app does NOT use: a <c>TestDatabase</c> already keeps moments as the app
    ///         does (<c>AddRask(storedTimes: …)</c>, <c>c.StoredTimes</c>, or <c>Rask:StoredTimes</c> in appsettings.json).
    ///     </para>
    ///     <para>
    ///         EF Core builds one model per context type for the whole test run, so the scope reaches a context type whose
    ///         model is first built inside it: start the <c>TestDatabase</c> inside the scope, over a context type of the
    ///         test's own (<c>TestDatabase.Start&lt;WallClockContext&gt;()</c>) that no test of the app's own mode uses.
    ///     </para>
    /// </remarks>
    /// <param name="stored">How the database keeps moments.</param>
    /// <param name="zone">
    ///     The wall clock's zone for the scope; none passed, the app's. <see cref="global::Rask.StoredTimes.Local" /> needs one.
    /// </param>
    /// <returns>The scope; disposing it restores what the test had.</returns>
    /// <exception cref="ArgumentException">
    ///     <see cref="global::Rask.StoredTimes.Local" /> with no zone passed, and none the app names.
    /// </exception>
    public static IDisposable StoredTimes(global::Rask.StoredTimes stored, TimeZoneInfo? zone = null)
    {
        global::Rask.Core.AppClockAdoption.Adopt();
        if (stored == global::Rask.StoredTimes.Local && zone is null && AmbientClock.NamedZone is null)
        {
            throw new ArgumentException(
                "StoredTimes.Local keeps moments as the wall clock of a zone, and neither the test nor the app names one: "
                + "pass it — Test.StoredTimes(StoredTimes.Local, TimeZoneInfo.FindSystemTimeZoneById(\"Europe/Budapest\")).",
                nameof(zone));
        }

        var shown = zone is null ? null : AmbientClock.UseZone(zone);
        var kept = AmbientClock.UseStoredTimes(stored);
        return new Restore(kept, shown);
    }

    // Restores in the reverse order the scopes were opened.
    private sealed class Restore(IDisposable kept, IDisposable? shown) : IDisposable
    {
        public void Dispose()
        {
            kept.Dispose();
            shown?.Dispose();
        }
    }
}
