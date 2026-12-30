using System.Text;

namespace Rask.Cli.Scaffolding;

// The wasm template: a standalone browser-WASM SPA.
internal static partial class ProjectGenerator
{
    /// <summary>Generates the <c>wasm</c> template (a standalone browser-WASM SPA) into <paramref name="targetDirectory"/>.</summary>
    public static ScaffoldResult GenerateWasm(string targetDirectory, string name, bool pwa,
        bool docker, string version, ServerBatteries? batteries = null)
    {
        // Both read off the batteries rather than taken as parameters beside them. Styling is one axis
        // with three answers; a bool alongside a ServerBatteries that already carries Styling is two
        // sources for one decision, and the caller that set only one of them is the bug. Localization is
        // the same argument plus a list: until #846 this parameter was accepted and never looked at, so
        // the template took --culture and scaffolded nothing.
        string[] cultures = batteries?.Localization == true ? [.. batteries.Cultures] : [];

        var resolved = (batteries ?? new ServerBatteries()) with { Pwa = pwa, Docker = docker };

        return new ScaffoldResult(
            TemplateMaterializer.Files(
                targetDirectory, "wasm", name, resolved, version,
                vsCode: VsCodeSetup.WasmBrowser),
            WasmNextSteps(name, docker, cultures.Length > 0, resolved.Tests))
        {
            // Rask.DevTools is named directly, like Rask.Old: its build/ hooks are what keep the
            // in-page devtools out of a Release publish, and a package's hooks are imported for a
            // DIRECT reference only.
            Packages = resolved.Tests
                ? ["Rask.Wasm", "Rask.Old", "Rask.DevTools", "Rask.Testing"]
                : ["Rask.Wasm", "Rask.Old", "Rask.DevTools"],
        };
    }

    /// <summary>The next-steps text printed after a standalone browser-WASM scaffold.</summary>
    private static string WasmNextSteps(string name, bool docker, bool localization, bool tests)
    {
        var steps = new StringBuilder();
        steps.Append("Created ").Append(name).Append(" (Rask browser-WASM SPA).\n\nNext steps:\n");
        steps.Append("  cd ").Append(name).Append('\n');
        steps.Append("  rask dev            # run with hot reload (or: dotnet run)\n");
        AppendTestStep(steps, tests);
        if (docker)
        {
            steps.Append("  docker build -t ").Append(name.ToLowerInvariant()).Append(" .   # then: docker run -p 8080:80 …\n");
        }

        if (localization)
        {
            // Said here rather than left to be discovered from a bundle report: a second language is the one
            // edit on this template that costs download rather than only code.
            steps.Append(
                "\nLanguages are listed in wwwroot/appsettings.json (\"Rask\": { \"Cultures\": [\"en\"] }), and\n"
                + "translations live in Resources/Strings.<culture>.json. A language other than English ships ICU,\n"
                + "which adds roughly a megabyte to the published bundle. See\n"
                + DocsSite.Guides + "localization/#in-the-browser.\n");
        }

        return steps.ToString();
    }
}
