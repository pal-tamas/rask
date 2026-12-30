using System.Text.RegularExpressions;
using Rask.Cli.Scaffolding;

namespace Rask.Cli;

/// <summary>
///     <c>rask doctor --render &lt;mode&gt;</c>: what in an app keeps its pages from running in a render mode — the readiness
///     diagnostics (RASK260, RASK331–RASK336) its build reports with <c>-p:RaskRender=&lt;mode&gt;</c>.
/// </summary>
/// <remarks>
///     The rules live in the analyzers, not here: the build is run once with the mode set, which turns the readiness findings
///     into errors, and each one is listed. Nothing is written to the project; the csproj line stays as it was.
/// </remarks>
internal static partial class RenderReadiness
{
    /// <summary>The render modes a project can name (<c>https://rask.sh/docs/guides/render-modes/</c>).</summary>
    public static readonly IReadOnlyList<string> Modes = ["server", "wasm", "auto"];

    /// <summary>The diagnostics that say a page cannot run in the browser as written.</summary>
    public static readonly IReadOnlySet<string> Ids = new HashSet<string>(StringComparer.Ordinal)
    {
        "RASK260", "RASK331", "RASK332", "RASK333", "RASK334", "RASK335", "RASK336",
    };

    /// <summary>The findings of one build in <paramref name="mode" />, one row each, or one row saying there are none.</summary>
    public static async Task<IReadOnlyList<DoctorCheck>> CheckAsync(
        IProcessRunner process, ProjectContext? project, string mode, CancellationToken cancellationToken)
    {
        var name = $"render {mode}";
        if (project is null)
        {
            return [new DoctorCheck(name, DoctorStatus.Skip, "no project here", "Run it inside the app's project directory.")];
        }

        ProcessResult built;
        try
        {
            built = await process.CaptureAsync(
                    "dotnet", ["build", $"-p:RaskRender={mode}", "-nologo", "-v:q", "-clp:NoSummary"], project.ProjectDirectory, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [new DoctorCheck(name, DoctorStatus.Fail, "dotnet build could not start", ex.Message)];
        }

        var output = built.StandardOutput + "\n" + built.StandardError;
        var findings = Findings(output, project.ProjectDirectory);
        if (findings.Count > 0)
        {
            return [.. findings.Select(f => new DoctorCheck(f.Id, DoctorStatus.Fail, $"{f.Where}: {f.Message}", null))];
        }

        if (built.ExitCode != 0)
        {
            var first = output.Split('\n').Select(static l => l.Trim()).FirstOrDefault(static l => l.Contains(": error ", StringComparison.Ordinal));
            return [new DoctorCheck(name, DoctorStatus.Warn, "the build failed before the readiness rules could be read", first)];
        }

        return [new DoctorCheck(name, DoctorStatus.Ok, $"nothing keeps a page from running under <RaskRender>{mode}</RaskRender>", null)];
    }

    /// <summary>The readiness diagnostics in a build's output, each once, as <c>file:line</c> under the project.</summary>
    internal static IReadOnlyList<(string Id, string Where, string Message)> Findings(string output, string projectDirectory)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return Diagnostic().Matches(output)
            .Select(static match => match.Groups)
            .Where(static groups => Ids.Contains(groups["id"].Value))
            .Select(groups => (Id: groups["id"].Value, Where: Where(groups, projectDirectory), Message: groups["message"].Value.Trim()))
            .Where(finding => seen.Add(finding.Id + " " + finding.Where))
            .ToList();
    }

    private static string Where(GroupCollection groups, string projectDirectory)
    {
        var file = groups["file"].Value.Trim();
        var relative = Path.IsPathRooted(file) ? Path.GetRelativePath(projectDirectory, file) : file;
        return $"{relative}:{groups["line"].Value}";
    }

    // `/app/Pages/PrintersPage.cs(20,40): error RASK331: 'contexts' hands … [/app/App.csproj]` — MSBuild's canonical line.
    [GeneratedRegex(@"^(?<file>[^\r\n]+?)\((?<line>\d+),\d+(?:,\d+,\d+)?\): (?:error|warning|info) (?<id>RASK\d+): (?<message>[^\r\n]*?)(?: \[[^\]\r\n]+\])?\r?$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Diagnostic();
}
