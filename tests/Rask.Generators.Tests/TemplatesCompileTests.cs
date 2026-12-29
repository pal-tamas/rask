using Microsoft.CodeAnalysis;
using Rask.Cli.Scaffolding;

namespace Rask.Generators.Tests;

/// <summary>
///     What <c>rask new</c> writes compiles against the framework as it is in this tree.
/// </summary>
/// <remarks>
///     The templates are in no project the solution builds, so a public rename used to leave every scaffold
///     broken with all the fast gates green; only the CLI build E2E, minutes in, said so. This compiles the
///     materialised C# in memory with the real generators. It proves the sources bind to today's public
///     surface. It does not prove restore, the project file, the MSBuild targets or a publish — the CLI build
///     E2E still owns those.
/// </remarks>
public class TemplatesCompileTests
{
    private static readonly ServerBatteries Everything = new()
    {
        Pwa = true,
        Data = true,
    };

    [Fact]
    public void A_bare_server_app_compiles()
    {
        var files = ProjectGenerator.GenerateServer("/app", "Shop", new ServerBatteries(), "9.9.9").Files;

        var errors = Errors(files, AppCompilation.ServerUsings);

        Assert.True(errors.Count == 0, Describe(errors));
    }

    [Fact]
    public void A_server_app_with_every_battery_compiles()
    {
        var files = ProjectGenerator.GenerateServer("/app", "Shop", Everything, "9.9.9").Files;

        var errors = Errors(files, AppCompilation.ServerUsings);

        Assert.True(errors.Count == 0, Describe(errors));
    }

    [Fact]
    public void A_browser_app_compiles()
    {
        var files = ProjectGenerator.GenerateWasm("/app", "Shop", pwa: true, docker: false, "9.9.9").Files;

        var errors = Errors(files, BrowserUsings);

        Assert.True(errors.Count == 0, Describe(errors));
    }

    private const string BrowserUsings = AppCompilation.SharedUsings + """
        global using Rask.Auth.Client;
        """;

    private static List<Diagnostic> Errors(IEnumerable<ScaffoldFile> files, string usings) =>
        // The app's own sources, not its test project.
        AppCompilation.Errors(
            files.Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.Contains(".Tests/", StringComparison.Ordinal))
                .Select(f => (f.Path, f.Content)),
            usings,
            OutputKind.ConsoleApplication);

    private static string Describe(List<Diagnostic> errors) =>
        $"{errors.Count} error(s) in the scaffold:\n" + string.Join('\n', errors.Take(25).Select(e => e.ToString()));
}
