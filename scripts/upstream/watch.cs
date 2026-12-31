#:property PublishAot=false
// What the followers ask GitHub before they run, while they run, and when they have not run (upstream.yml, upstream-follow.yml, nightly.yml).
//
//   dotnet run scripts/upstream/watch.cs -- quiet                 0: none of our ci/** branches is on its way; 3: one is, and which
//   dotnet run scripts/upstream/watch.cs -- wait <follower>...    marks them on upstream-waits/<follower>: followed again when main's ci passes, or within three hours
//   dotnet run scripts/upstream/watch.cs -- yield <run> <follower>...
//                                                                 beside the followers' run: once a ci/** run of ours starts, marks what has not finished and cancels the run
//   dotnet run scripts/upstream/watch.cs -- silent <days>         opens (or closes) the one issue that says which followers have not come to a verdict for that long, and why
//
// Needs gh, GH_TOKEN and GITHUB_REPOSITORY. To quiet, GitHub not answering reads as "one is on its way": a follower that waits costs a few
// hours, one that lands under a car costs the car its proof.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

var repo = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") ?? "";
var api = $"repos/{repo}";
switch (args)
{
    case ["quiet"]:
        var busy = Busy(betweenRuns: true);
        Console.WriteLine(busy is null ? "quiet: none of our ci/** branches is on its way" : $"::notice title=the followers wait::{busy}");
        return busy is null ? 0 : 3;
    case ["wait", .. var names]:
        Wait(names);
        return 0;
    case ["yield", var run, .. var names]:
        return Yield(run, names);
    case ["silent", var days]:
        return Silent(int.Parse(days, CultureInfo.InvariantCulture));
    default:
        Console.Error.WriteLine("usage: watch.cs quiet | wait <follower>... | yield <run> <follower>... | silent <days>");
        return 2;
}

// What of ours is on its way, or null. A run queued or going; and, unless only that is asked, a branch whose last run passed within half a
// day and which still stands: a car between its push run, its whole run and main has no run going, and a follower landing then takes its proof.
// A cancelled run is no verdict: the one before it says where the car stands.
string? Busy(bool betweenRuns)
{
    var since = DateTimeOffset.UtcNow.AddHours(-24).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    if (Gh("api", "--paginate", $"{api}/actions/runs?created=%3E%3D{since}&per_page=100", "--jq",
            """.workflow_runs[] | select((.head_branch // "") | startswith("ci/")) | [.id, .status, (.conclusion // ""), .head_branch, .head_sha, .updated_at, .path] | @tsv""") is not { } listed)
    {
        return betweenRuns ? "GitHub did not say which runs are going" : null;
    }

    var runs = Lines(listed).Select(static line => line.Split('\t')).Select(static f => (Id: f[0], Status: f[1], Conclusion: f[2], Branch: f[3], Sha: f[4], Updated: DateTimeOffset.Parse(f[5], CultureInfo.InvariantCulture), Path: f[6])).ToArray();
    if (runs.FirstOrDefault(static r => r.Status != "completed") is { Id: not null } going)
    {
        return $"run {going.Id} of {going.Branch} is {going.Status}";
    }

    if (!betweenRuns)
    {
        return null;
    }

    if (Gh("api", "--paginate", $"{api}/git/matching-refs/heads/ci/", "--jq", """.[] | [(.ref | sub("refs/heads/"; "")), .object.sha] | @tsv""") is not { } standing)
    {
        return "GitHub did not say which branches stand";
    }

    foreach (var (branch, sha) in Lines(standing).Select(static line => line.Split('\t')).Select(static f => (f[0], f[1])))
    {
        var last = runs.Where(r => r.Branch == branch && r.Sha == sha && r.Path is ".github/workflows/ci.yml" or ".github/workflows/full.yml")
            .Where(static r => r.Conclusion is not ("cancelled" or "skipped")).OrderByDescending(static r => r.Updated).FirstOrDefault();
        if (last is { Id: not null, Conclusion: "success" } && last.Updated > DateTimeOffset.UtcNow.AddHours(-12))
        {
            return $"{branch} passed run {last.Id} and has not landed yet";
        }
    }

    return null;
}

void Wait(string[] names)
{
    var main = Gh("api", $"{api}/git/ref/heads/main", "--jq", ".object.sha")?.Trim() ?? throw new InvalidOperationException("GitHub did not say where main is");
    foreach (var name in names)
    {
        // Made, or moved when it stands already. The branch's name is what is read, never its commit.
        if (Gh("api", "-X", "POST", $"{api}/git/refs", "-f", $"ref=refs/heads/upstream-waits/{name}", "-f", $"sha={main}") is null
            && Gh("api", "-X", "PATCH", $"{api}/git/refs/heads/upstream-waits/{name}", "-f", $"sha={main}", "-F", "force=true") is null)
        {
            throw new InvalidOperationException($"upstream-waits/{name} could not be written");
        }

        Console.WriteLine($"{name} waits: followed again when main's ci passes, or within three hours.");
    }
}

int Yield(string run, string[] names)
{
    // A job may run for six hours. Past that, each follower's own look (quiet, before its gates and before its push) is what is left.
    var until = DateTimeOffset.UtcNow.AddMinutes(340);
    var every = TimeSpan.FromSeconds(int.Parse(Environment.GetEnvironmentVariable("YIELD_EVERY") ?? "120", CultureInfo.InvariantCulture));
    while (DateTimeOffset.UtcNow < until)
    {
        // Before the jobs are read, so that a land job not yet going in what they say sees this car itself.
        var busy = Busy(betweenRuns: false);
        if (Gh("api", "--paginate", $"{api}/actions/runs/{run}/jobs?per_page=100", "--jq", """.jobs[] | [.name, .status] | @tsv""") is { } listed)
        {
            var jobs = Lines(listed).Select(static line => line.Split('\t')).Select(static f => (Name: f[0], Status: f[1])).ToArray();
            var left = names.Where(name => !jobs.Any(job => job.Name == $"{name} / report" && job.Status == "completed")).ToArray();
            if (left.Length == 0)
            {
                return 0;
            }

            // Never in the middle of a landing: main would have the commit and nobody would have asked for its verdict. The land job looks for
            // itself before it pushes, so one that starts now pushes nothing.
            if (busy is not null && !jobs.Any(static job => job.Name.EndsWith(" / land", StringComparison.Ordinal) && job.Status == "in_progress"))
            {
                Console.WriteLine($"::notice title=the followers make way::{busy}");
                Wait(left);
                _ = Gh("run", "cancel", run, "--repo", repo);
                return 0;
            }
        }

        Thread.Sleep(every);
    }

    return 0;
}

int Silent(int days)
{
    const string Title = "The upstream followers have not run";
    var here = Path.Combine(Directory.GetCurrentDirectory(), "scripts/upstream");
    using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(here, "followers.json")));
    var missing = registry.RootElement.GetProperty("followers").EnumerateArray().Select(static f => f.GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal);
    var limit = DateTimeOffset.UtcNow.AddDays(-days);

    // A follower no run has decided yet counts from the last change of the list it is on.
    if (Gh("api", $"{api}/commits?path=scripts/upstream/followers.json&per_page=1", "--jq", ".[0].commit.committer.date") is not { } listedAt
        || Gh("api", "--paginate", $"{api}/actions/workflows/upstream.yml/runs?created=%3E%3D{limit:yyyy-MM-ddTHH:mm:ssZ}&per_page=100", "--jq", """.workflow_runs[] | select(.conclusion != "skipped") | .id""") is not { } listed)
    {
        Console.Error.WriteLine("silent: GitHub did not answer");
        return 1;
    }

    foreach (var run in Lines(listed))
    {
        if (missing.Count == 0)
        {
            break;
        }

        // "Decided" is the report job's last step, which runs once the follower landed, had nothing to land, or asked for a person.
        if (Gh("api", "--paginate", $"{api}/actions/runs/{run}/jobs?per_page=100", "--jq",
                """.jobs[] | select(any(.steps[]?; .name == "Decided" and .conclusion == "success")) | .name""") is not { } decided)
        {
            Console.Error.WriteLine($"silent: GitHub did not answer for run {run}");
            return 1;
        }

        missing.ExceptWith(Lines(decided).Where(static name => name.EndsWith(" / report", StringComparison.Ordinal)).Select(static name => name[..^" / report".Length]));
    }

    if (missing.Count == 0 || DateTimeOffset.Parse(listedAt.Trim(), CultureInfo.InvariantCulture) > limit)
    {
        Console.WriteLine($"silent: {(missing.Count == 0 ? "every follower came to a verdict" : "the list is newer than that")} within {days} days");
        return Issue("--close", Title, "They run again.");
    }

    var off = new[] { "upstream.yml", "upstream-follow.yml" }.Where(file => Gh("api", $"{api}/actions/workflows/{file}", "--jq", ".state")?.Trim() is { } state && state != "active").ToArray();
    var body = Path.Combine(Path.GetTempPath(), $"upstream-silent-{Environment.ProcessId}.md");
    File.WriteAllText(body, $"""
        No verdict for {days} days: {string.Join(", ", missing.Order(StringComparer.Ordinal).Select(static name => $"`{name}`"))}.

        {(off.Length > 0
            ? "The workflow is switched off. Switch it on:\n\n```\n" + string.Join('\n', off.Select(file => $"gh workflow enable {file} -R {repo}")) + "\n```"
            : $"The workflow is on, so look at its last runs: `gh run list -R {repo} --workflow upstream.yml`. A follower has no verdict when a `ci/**` run was always on its way, when main was red, or when its upstream did not answer.")}

        <sub>Opened by `.github/workflows/nightly.yml`, which updates this issue rather than opening another, and closes it once every follower has run.</sub>
        """);
    return Issue(Title, body);

    int Issue(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(here, "issue.sh"), arguments))!;
        process.WaitForExit();
        return process.ExitCode;
    }
}

static IEnumerable<string> Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

// What gh prints, or null when it failed. A read is asked three times: one bad gateway is no answer about anything.
static string? Gh(params string[] arguments)
{
    var writes = arguments.Contains("-X") || arguments is ["run", ..];
    for (var left = writes ? 1 : 3; left > 0; left--)
    {
        using var process = Process.Start(new ProcessStartInfo("gh", arguments) { RedirectStandardOutput = true })!;
        var said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0)
        {
            return said;
        }

        if (left > 1)
        {
            Thread.Sleep(TimeSpan.FromSeconds(int.Parse(Environment.GetEnvironmentVariable("GH_PAUSE") ?? "10", CultureInfo.InvariantCulture)));
        }
    }

    return null;
}
