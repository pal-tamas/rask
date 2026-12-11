using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask ci sweep</c> — so neither the box's disk nor GitHub's storage fills up: on the box (<c>ci-sweep.sh</c>, as root over
/// ssh) the rehearsal copies, containers, images and files a killed run left once six hours old, dangling images, and the
/// build cache older than <c>--cache-age</c>; on GitHub the repository's artifacts and Actions caches older than
/// <c>--keep-days</c>. Never touched: production's containers, databases, volumes and backups, or any tagged image.
/// </summary>
internal sealed partial class CiCommand
{
    private async Task<int> SweepAsync(ParsedArguments parsed, CancellationToken cancellationToken)
    {
        var age = parsed.Option("cache-age") ?? "168h";
        if (!CacheAge().IsMatch(age))
        {
            return Fail($"--cache-age '{age}' is no age in hours (e.g. 168h).");
        }

        if (!int.TryParse(parsed.Option("keep-days") ?? "7", NumberStyles.None, CultureInfo.InvariantCulture, out var keepDays) || keepDays is < 1 or > 400)
        {
            return Fail($"--keep-days '{parsed.Option("keep-days")}' is no number of days (1-400).");
        }

        if (ReadBox(parsed.Option("host")) is not { } found)
        {
            return 1;
        }

        var (host, box) = found;
        var swept = await SweepBoxAsync(host, box, age, cancellationToken).ConfigureAwait(false);
        var github = await SweepGitHubAsync(keepDays, cancellationToken).ConfigureAwait(false);
        return swept && github ? 0 : 1;
    }

    /// <summary>The box's half, its output printed and kept in the job's summary; whether it ran.</summary>
    internal async Task<bool> SweepBoxAsync(string host, RehearsalBox box, string age, CancellationToken cancellationToken)
    {
        var script = BoxScript.Render(BoxScript.Load("ci-sweep.sh"), [new("db", box.Database), new("home", box.Home), new("server", box.Server)]);
        var answer = await _process.CaptureAsync("ssh", BoxScript.SshArguments(SshTarget.Parse(host), script, "ci-sweep", [age]), null, cancellationToken)
            .ConfigureAwait(false);
        await Console.Out.WriteAsync(answer.StandardOutput.AsMemory(), cancellationToken).ConfigureAwait(false);
        if (answer.StandardError.Length > 0)
        {
            Console.WriteErrorLine(answer.StandardError.TrimEnd(), answer.ExitCode == 0 ? ConsoleStyle.Warning : ConsoleStyle.Error);
        }

        Summarize($"### The box\n```\n{answer.StandardOutput.TrimEnd()}\n```\n");
        return answer.ExitCode == 0;
    }

    private async Task<bool> SweepGitHubAsync(int keepDays, CancellationToken cancellationToken)
    {
        using var http = CreateHttpClient();
        if (GitHubRest.FromEnvironment(ReadEnvironment, http) is not { } github)
        {
            Console.WriteLine("GitHub: no GITHUB_REPOSITORY and token here, so no artifact or cache was looked at.", ConsoleStyle.Dim);
            return true;
        }

        var cutoff = TimeProvider.System.GetUtcNow().AddDays(-keepDays);
        try
        {
            var artifacts = (await github.ListAsync("actions/artifacts", "artifacts", cancellationToken).ConfigureAwait(false))
                .Where(a => !a.GetProperty("expired").GetBoolean() && Older(a, "created_at", cutoff))
                .Select(static a => ($"actions/artifacts/{a.GetProperty("id").GetInt64()}", "artifact " + a.GetProperty("name").GetString()));
            var caches = (await github.ListAsync("actions/caches", "actions_caches", cancellationToken).ConfigureAwait(false))
                .Where(c => Older(c, "last_accessed_at", cutoff))
                .Select(static c => ($"actions/caches/{c.GetProperty("id").GetInt64()}", "cache " + c.GetProperty("key").GetString()));
            var removed = 0;
            foreach (var (path, what) in artifacts.Concat(caches).ToArray())
            {
                if (await github.DeleteAsync(path, cancellationToken).ConfigureAwait(false))
                {
                    await Console.Out.WriteLineAsync(what.AsMemory(), cancellationToken).ConfigureAwait(false);
                    removed++;
                }
            }

            Summarize($"### GitHub: {removed} artifacts and caches older than {keepDays} days removed\n");
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.WriteErrorLine($"GitHub's artifacts and caches could not be swept: {ex.Message}", ConsoleStyle.Error);
            return false;
        }
    }

    private static bool Older(JsonElement item, string property, DateTimeOffset cutoff) =>
        item.TryGetProperty(property, out var value) && value.GetDateTimeOffset() < cutoff;

    [GeneratedRegex("^[0-9]{1,4}h$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CacheAge();
}
