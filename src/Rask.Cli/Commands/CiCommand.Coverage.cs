using System.Globalization;
using System.Text;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask ci coverage</c> — the tests' coverage held to a floor that only rises (<see cref="CoverageFloor"/>).
/// <c>check &lt;results&gt; &lt;baseline&gt;</c> merges the run's Cobertura files into one report with the app's
/// <c>reportgenerator</c> tool (HTML and the job summary, in <c>&lt;results&gt;/coverage</c>) and fails under the floor;
/// <c>raise &lt;run-id&gt; &lt;baseline&gt;</c> takes a CI run's <c>coverage</c> artifact (<c>gh</c>) and raises the floor to it.
/// </summary>
internal sealed partial class CiCommand
{
    private Task<int> CoverageAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        arguments[0] is "check"
            ? CheckCoverageAsync(arguments[1], arguments[2], cancellationToken)
            : RaiseCoverageAsync(arguments[1], arguments[2], cancellationToken);

    private async Task<int> CheckCoverageAsync(string results, string baseline, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_workingDirectory, results);
        var files = _fileSystem.DirectoryExists(directory)
            ? _fileSystem.ListFilesRecursive(directory, "coverage.cobertura.xml")
            : [];
        if (files.Count == 0)
        {
            await Console.Out.WriteLineAsync($"::error::The test run left no coverage (coverage.cobertura.xml under {results}).".AsMemory(), cancellationToken).ConfigureAwait(false);
            return 1;
        }

        var report = Path.Combine(directory, "coverage");
        if (await _process.RunAsync("dotnet", ["tool", "restore"], _workingDirectory, cancellationToken).ConfigureAwait(false) != 0
            || await _process.RunAsync("dotnet", ReportArguments(files, report), _workingDirectory, cancellationToken).ConfigureAwait(false) != 0)
        {
            await Console.Out.WriteLineAsync("::error::reportgenerator could not merge the coverage (is it in the app's dotnet-tools.json?).".AsMemory(), cancellationToken).ConfigureAwait(false);
            return 1;
        }

        var measured = CoverageFloor.Measure(_fileSystem.ReadAllText(Path.Combine(report, "Cobertura.xml")));
        var floor = CoverageFloor.Read(ReadBaseline(baseline));
        var under = measured.IsUnder(floor);
        Summarize(CoverageSummary(measured, floor, baseline, under, Path.Combine(report, "SummaryGithub.md")));
        if (under)
        {
            await Console.Out.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"::error::Coverage dropped under the floor: line {measured.Line:0.00}% (floor {floor.Line:0.0}%), branch {measured.Branch:0.00}% (floor {floor.Branch:0.0}%). Add the tests, or name why in the pull request.").AsMemory(), cancellationToken).ConfigureAwait(false);
            return 1;
        }

        return 0;
    }

    /// <summary>The <c>dotnet reportgenerator</c> that merges every Cobertura of the run into one report.</summary>
    internal static IReadOnlyList<string> ReportArguments(IReadOnlyList<string> files, string report) =>
    [
        "reportgenerator", "-reports:" + string.Join(';', files), "-targetdir:" + report,
        "-reporttypes:Html;MarkdownSummaryGithub;Cobertura", "-verbosity:Warning",
    ];

    private string CoverageSummary(Coverage measured, Coverage floor, string baseline, bool under, string perClass)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"## Coverage\n\n| | measured | floor ({baseline}) |\n|---|---:|---:|\n");
        text.Append(CultureInfo.InvariantCulture, $"| line | {measured.Line:0.00}% | {floor.Line:0.0}% |\n| branch | {measured.Branch:0.00}% | {floor.Branch:0.0}% |\n\n");
        text.Append(under ? "Coverage **dropped under the floor**.\n" : "The floor holds.\n");
        if (!under && floor.IsUnder(measured.Floored))
        {
            var run = ReadEnvironment("GITHUB_RUN_ID") ?? "<run-id>";
            text.Append(CultureInfo.InvariantCulture, $"Coverage rose: `rask ci coverage raise {run} {baseline}` raises the floor to it.\n");
        }

        if (_fileSystem.FileExists(perClass))
        {
            text.Append("\n<details><summary>Per class</summary>\n\n").Append(_fileSystem.ReadAllText(perClass)).Append("\n</details>\n");
        }

        return text.ToString();
    }

    private async Task<int> RaiseCoverageAsync(string run, string baseline, CancellationToken cancellationToken)
    {
        if (!long.TryParse(run, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return Fail($"'{run}' is no run id.");
        }

        var download = Path.Combine(Path.GetTempPath(), "rask-coverage-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (await _process.RunAsync("gh", ["run", "download", run, "-n", "coverage", "-D", download], _workingDirectory, cancellationToken).ConfigureAwait(false) != 0)
            {
                Console.WriteErrorLine($"Run {run}'s coverage artifact could not be downloaded.", ConsoleStyle.Error);
                return 1;
            }

            var report = _fileSystem.DirectoryExists(download) && _fileSystem.ListFilesRecursive(download, "Cobertura.xml") is [var found, ..] ? found : null;
            if (report is null)
            {
                Console.WriteErrorLine($"Run {run}'s coverage artifact holds no Cobertura.xml.", ConsoleStyle.Error);
                return 1;
            }

            var measured = CoverageFloor.Measure(_fileSystem.ReadAllText(report));
            var old = CoverageFloor.Read(ReadBaseline(baseline));
            var raised = measured.Floored.AtLeast(old);
            _fileSystem.WriteAllText(Path.Combine(_workingDirectory, baseline), CoverageFloor.Write(raised));
            await Console.Out.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{baseline}: line {old.Line:0.0} -> {raised.Line:0.0}, branch {old.Branch:0.0} -> {raised.Branch:0.0} (run {run} measured {measured.Line:0.00} / {measured.Branch:0.00})").AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }
        finally
        {
            if (Directory.Exists(download))
            {
                Directory.Delete(download, recursive: true);
            }
        }
    }

    private string ReadBaseline(string baseline)
    {
        var path = Path.Combine(_workingDirectory, baseline);
        return _fileSystem.FileExists(path) ? _fileSystem.ReadAllText(path) : string.Empty;
    }
}
