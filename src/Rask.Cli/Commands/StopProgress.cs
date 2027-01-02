using System.Globalization;
using System.Text.RegularExpressions;

namespace Rask.Cli.Commands;

/// <summary>
/// What a stopping app is still waiting for, read from its log. <c>Rask.Jobs</c> logs
/// <c>Stopping: no new job is claimed; waiting for 1 running job(s) to finish: AtPrinter (3m12s)</c>, and Rask.Server
/// <c>Stopping: waiting for 1 uninterruptible call(s) to finish: PrinterWork.Reset (12s)</c>, every few seconds while it
/// drains; the log is the one signal every image has, whatever its base or its tools.
/// </summary>
internal static partial class StopProgress
{
    /// <summary>
    /// The last report of each kind in <paramref name="logs"/>, as <c>1 job: AtPrinter (3m12s)</c>,
    /// <c>1 call: PrinterWork.Reset (12s)</c>, or both joined by <c>; </c> — <c>null</c> when there is none.
    /// </summary>
    internal static string? Finishing(string logs)
    {
        string[] said = [.. new[] { Last(JobReport(), logs, "job"), Last(CallReport(), logs, "call") }.OfType<string>()];
        return said.Length == 0 ? null : string.Join("; ", said);
    }

    private static string? Last(Regex report, string logs, string noun)
    {
        var reports = report.Matches(logs);
        if (reports.Count == 0)
        {
            return null;
        }

        var last = reports[^1];
        var count = int.Parse(last.Groups["count"].Value, CultureInfo.InvariantCulture);
        return $"{count} {noun}{(count == 1 ? string.Empty : "s")}: {last.Groups["what"].Value.Trim()}";
    }

    // Plain text in the simple console format, a JSON string in the json one: the list ends at a quote or the line.
    [GeneratedRegex(@"waiting for (?<count>\d+) running job\(s\) to finish: (?<what>[^""\r\n]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex JobReport();

    [GeneratedRegex(@"waiting for (?<count>\d+) uninterruptible call\(s\) to finish: (?<what>[^""\r\n]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CallReport();
}
