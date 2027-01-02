namespace Rask.Cli.Scaffolding;

/// <summary>
/// The batteries a template can pre-wire, as resolved from <c>rask new</c>'s flags.
/// </summary>
/// <remarks>
/// A record rather than a row of <see cref="bool"/> parameters: the generator's call sites read as
/// <c>batteries.Data</c> instead of positional <c>true, false, true</c>, and a new choice doesn't churn every
/// caller and test. The server batteries themselves are not in it: every one is always on in a RaskApp, so only
/// the database (<c>--no-data</c>), and what a project ships beside the app, are choices.
///
/// <para>
/// <b>Every property here defaults to <c>false</c>, and that is not what <c>rask new</c> defaults to.</b>
/// The command turns on every battery the chosen template supports — see
/// <c>BatterySelection.ToBatteries</c>, which owns that decision because it is the only place that knows the
/// template. This type stays the neutral carrier, so <c>new ServerBatteries()</c> keeps meaning
/// "explicitly nothing" for the generators, their tests, and callers that want a deliberately lean
/// project.
/// </para>
/// </remarks>
internal sealed record ServerBatteries
{
    /// <summary>Translate the UI: per-language catalogs, a negotiated culture, and a switcher.</summary>
    public bool Localization { get; init; }

    /// <summary>
    /// The languages to scaffold a catalog for, comma-joined and ordered — the first is the default that
    /// negotiation falls back to.
    /// </summary>
    /// <remarks>
    /// A <b>string</b> rather than a list, and that is not a style choice. This type is a record, so a
    /// collection property would silently degrade its synthesized value equality to reference equality:
    /// two batteries describing the same languages would compare unequal, and the tests that compare
    /// battery values would start failing in some later, unrelated change. <see cref="Cultures"/> is the
    /// readable view.
    /// </remarks>
    public string CultureList { get; init; } = "";

    /// <summary>The configured languages, in order.</summary>
    public IEnumerable<string> Cultures =>
        CultureList.Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>An installable PWA: manifest, icon, and offline page.</summary>
    /// <remarks>
    /// Only the browser-WASM templates read it, as the browser app's <c>host.UsePwa</c>. A server's PWA is one of its
    /// batteries, and every server battery is always on.
    /// </remarks>
    public bool Pwa { get; init; }

    /// <summary>A database + EF Core: an <c>AppDbContext</c> and the Rask.Data interceptors.</summary>
    /// <remarks>
    /// The one server battery a project can do without, and the only one with a flag (<c>--no-data</c>): everything else
    /// is always on, and stays inert until its external piece is configured. The batteries that keep their rows in the
    /// app's database (jobs, mail, cache, storage, snapshots, the console) go with it.
    /// </remarks>
    public bool Data { get; init; }

    /// <summary>A Dockerfile and .dockerignore.</summary>
    public bool Docker { get; init; }

    /// <summary>
    /// The app's wall-clock zone, an IANA id (<c>--time-zone</c>), written as <c>Rask:TimeZone</c> in place of the
    /// template's <c>America/New_York</c>; null keeps the template's.
    /// </summary>
    public string? TimeZone { get; init; }

    /// <summary>A test project beside the app, with one passing test, so `dotnet test` is green from the start.</summary>
    /// <remarks>Not a battery the app runs with, but decided the same way: on unless <c>--no-tests</c>.</remarks>
    public bool Tests { get; init; }

    /// <summary>
    /// Applies the flags' implications, so a caller can pass just what the user typed.
    /// </summary>
    /// <remarks>
    /// Naming a language is asking for localization; asking for localization with no language named means English,
    /// which is what an app gets before it adds a second one.
    /// </remarks>
    public ServerBatteries Normalized()
    {
        var localization = Localization || CultureList.Length > 0;

        return this with
        {
            Localization = localization,
            CultureList = localization && CultureList.Length == 0 ? "en" : CultureList,
        };
    }
}
