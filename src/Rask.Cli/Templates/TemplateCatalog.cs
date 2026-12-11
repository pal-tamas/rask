namespace Rask.Cli.Templates;

/// <summary>
/// The set of templates <c>rask new</c> can create, kept in one place so both the command and its tests
/// read the same source of truth. Every template is generated directly by <see cref="Scaffolding.ProjectGenerator"/>.
/// </summary>
internal static class TemplateCatalog
{
    /// <summary>Feature flags every web template supports.</summary>
    /// <remarks>
    ///     <c>tailwind</c> and <c>bootstrap</c> are not here: they are the styling AXIS rather than
    ///     features, every template understands them, and the parser handles them before this list is
    ///     consulted.
    ///
    ///     <para>
    ///     <c>localization</c> is here for all three, which it was not between #849 and #846: the
    ///     browser-WASM generators used to accept the flag and scaffold no catalogs and no negotiation, so
    ///     it was struck off both WASM templates rather than left as a silent no-op. They emit both now,
    ///     plus the ICU the browser needs to resolve a culture at all, so the flag means the same thing on
    ///     every template that lists it.
    ///     </para>
    ///
    ///     <para>
    ///     The server batteries are not flags at all: every one is always on in a RaskApp, so the only choice
    ///     a template with an ASP.NET host offers is the database (<c>data</c>). <c>pwa</c> is a WASM
    ///     template's, the browser app's <c>host.UsePwa</c>; a server's PWA is one of its batteries.
    ///     </para>
    /// </remarks>
    private static readonly string[] WebFlags = ["docker"];

    public static IReadOnlyList<TemplateInfo> All { get; } =
    [
        // Server is just a server; "tests" — the <name>.Tests project — is on both templates.
        new("server", "Rask Server app",
            new HashSet<string>(
                [.. WebFlags, "data", "tests"],
                StringComparer.Ordinal),
            ShipsLocalization: true),
        // Localized like the server, its list of languages in wwwroot/appsettings.json. English alone ships no ICU, and
        // the build adds it when the list names another language.
        new("wasm", "Rask browser-WASM SPA",
            new HashSet<string>([.. WebFlags, "pwa", "tests"], StringComparer.Ordinal),
            ShipsLocalization: true),
    ];

    /// <summary>The default template when none is specified — a server-rendered app.</summary>
    public static TemplateInfo Default => All[0];

    /// <summary>The accepted <c>--template</c> values, for the schema's choice list, help, and completion.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. All.Select(template => template.Key)];

    public static bool TryGet(string key, out TemplateInfo template)
    {
        var match = All.FirstOrDefault(candidate => candidate.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        template = match ?? Default;
        return match is not null;
    }
}
