#:property PublishAot=false
// What the followers ask GitHub before they run, while they run, and when they have not run (upstream.yml, upstream-follow.yml, nightly.yml, ci.yml).
//
//   dotnet run scripts/upstream/watch.cs -- due               names the followers no run has looked for in 20 hours
//   dotnet run scripts/upstream/watch.cs -- may               0: what moved may take the runners and main now; 3: not now, and why
//   dotnet run scripts/upstream/watch.cs -- wait <follower>   marks it on upstream-waits/<follower>, whose commit says since when
//   dotnet run scripts/upstream/watch.cs -- done <follower>   takes the mark away
//   dotnet run scripts/upstream/watch.cs -- yield <run>       beside the followers' run: cancels it once a ci/** run of ours starts under its gates
//   dotnet run scripts/upstream/watch.cs -- silent <hours>    opens (or closes) the one issue that says which followers have not looked for that long, and why
//
// Every follower LOOKS every day, whatever is on its way: it only reads, and mostly nothing moved. What moved may be gated and landed between
// 01:00 and 05:00 UTC, when our cars go after it; at any other hour when none of them is on its way; and beside one once it has waited for a day.
//
// Needs gh, GH_TOKEN and GITHUB_REPOSITORY. To may, GitHub not answering reads as "one is on its way": a follower that waits costs a few
// hours, one that lands under a car costs the car its proof. To due, as "nobody has looked": one look more costs minutes.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

var repo = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") ?? "";
var api = $"repos/{repo}";
Dictionary<string, string>? marks = null;
var here = Path.Combine(Directory.GetCurrentDirectory(), "scripts/upstream");
switch (args)
{
    case ["due"]:
        Due();
        return 0;
    case ["may"]:
        var first = GoesFirst();
        var busy = first is null ? Busy(betweenRuns: true) : null;
        Console.WriteLine(busy is null ? $"may: {first ?? "none of our ci/** branches is on its way"}" : $"::notice title=what moved waits::{busy}");
        return busy is null ? 0 : 3;
    case ["wait", var name]:
        Wait(name);
        return 0;
    case ["done", var name]:
        _ = Gh("api", "-X", "DELETE", $"{api}/git/refs/heads/upstream-waits/{name}");
        return 0;
    case ["yield", var run]:
        return Yield(run);
    case ["silent", var hours]:
        return Silent(int.Parse(hours, CultureInfo.InvariantCulture));
    default:
        Console.Error.WriteLine("usage: watch.cs due | may | wait <follower> | done <follower> | yield <run> | silent <hours>");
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

string[] Followers()
{
    using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(here, "followers.json")));
    return [.. registry.RootElement.GetProperty("followers").EnumerateArray().Select(static f => f.GetProperty("name").GetString()!)];
}

// Those no run has looked for since, or null when GitHub did not say. "Looked" is the follow job's step once its upstream has answered.
HashSet<string>? NotLooked(DateTimeOffset since)
{
    var missing = Followers().ToHashSet(StringComparer.Ordinal);
    if (Gh("api", "--paginate", $"{api}/actions/workflows/upstream.yml/runs?created=%3E%3D{since:yyyy-MM-ddTHH:mm:ssZ}&per_page=100", "--jq", """.workflow_runs[] | select(.conclusion != "skipped") | .id""") is not { } listed)
    {
        return null;
    }

    foreach (var run in Lines(listed).TakeWhile(_ => missing.Count > 0))
    {
        if (Gh("api", "--paginate", $"{api}/actions/runs/{run}/jobs?per_page=100", "--jq",
                """.jobs[] | select(any(.steps[]?; .name == "Looked" and .conclusion == "success")) | .name""") is not { } looked)
        {
            return null;
        }

        missing.ExceptWith(Lines(looked).Select(static name => name.Split(" / ")[0]));
    }

    return missing;
}

// GitHub not answering reads as "nobody has looked": one look more costs minutes.
void Due()
{
    var look = NotLooked(DateTimeOffset.UtcNow.AddHours(-20));
    foreach (var name in Followers().Where(name => look?.Contains(name) ?? true))
    {
        Console.WriteLine(name);
    }
}

// Why what moved goes before our cars, or null when it waits for them.
string? GoesFirst()
{
    var now = Environment.GetEnvironmentVariable("WATCH_HOUR") is { Length: > 0 } hour ? int.Parse(hour, CultureInfo.InvariantCulture) : DateTimeOffset.UtcNow.Hour;
    if (now is >= 1 and < 5)
    {
        return "between 01:00 and 05:00 UTC the followers go first";
    }

    return Followers().FirstOrDefault(name => WaitsSince(name) < DateTimeOffset.UtcNow.AddHours(-24)) is { } waiting
        ? $"{waiting} has waited for a day"
        : null;
}

// Since when it waits to land, or null when it does not.
DateTimeOffset? WaitsSince(string name) =>
    (marks ??= Lines(Gh("api", "--paginate", $"{api}/git/matching-refs/heads/upstream-waits/", "--jq", """.[] | [(.ref | sub("refs/heads/upstream-waits/"; "")), .object.sha] | @tsv""") ?? "")
        .Select(static line => line.Split('\t')).ToDictionary(static f => f[0], static f => f[1], StringComparer.Ordinal)).TryGetValue(name, out var mark)
    && Gh("api", $"{api}/git/commits/{mark}", "--jq", ".committer.date") is { } since
        ? DateTimeOffset.Parse(since.Trim(), CultureInfo.InvariantCulture)
        : null;

// A mark that stands keeps its day.
void Wait(string name)
{
    if (WaitsSince(name) is { } since)
    {
        Console.WriteLine($"{name} waits since {since:yyyy-MM-dd HH:mm} UTC.");
        return;
    }

    var tree = Gh("api", $"{api}/commits/main", "--jq", ".commit.tree.sha")?.Trim() ?? throw new InvalidOperationException("GitHub did not say where main is");
    var mark = Gh("api", "-X", "POST", $"{api}/git/commits", "-f", $"message=chore: {name} waits to land", "-f", $"tree={tree}", "--jq", ".sha")?.Trim()
               ?? throw new InvalidOperationException($"{name}'s mark could not be written");
    if (Gh("api", "-X", "POST", $"{api}/git/refs", "-f", $"ref=refs/heads/upstream-waits/{name}", "-f", $"sha={mark}") is null)
    {
        throw new InvalidOperationException($"upstream-waits/{name} could not be written");
    }

    Console.WriteLine($"{name} waits: it lands when no car of ours is on its way, after 01:00 UTC, or once it has waited for a day.");
}

int Yield(string run)
{
    // A job may run for six hours. Past that, the landing's own question is what is left.
    var until = DateTimeOffset.UtcNow.AddMinutes(340);
    var every = TimeSpan.FromSeconds(int.Parse(Environment.GetEnvironmentVariable("YIELD_EVERY") ?? "120", CultureInfo.InvariantCulture));
    for (var done = 0; done < 2 && DateTimeOffset.UtcNow < until; Thread.Sleep(every))
    {
        if (Gh("api", "--paginate", $"{api}/actions/runs/{run}/jobs?per_page=100", "--jq", """.jobs[] | [.name, .status] | @tsv""") is not { } listed)
        {
            continue;
        }

        // Nothing but this job goes on, twice: those that go on their own are listed only once the chain's landing has ended.
        var going = Lines(listed).Select(static line => line.Split('\t')).Where(static f => f[1] != "completed" && f[0] != "yield").Select(static f => f[0]).ToArray();
        done = going.Length == 0 ? done + 1 : 0;

        // Only the gates make way: a look is done in minutes, and a landing is not cut in half.
        if (going.Any(static name => name.Contains("gates / ", StringComparison.Ordinal)) && !going.Any(static name => name.Split(" / ")[^1] == "land")
            && Busy(betweenRuns: false) is { } busy && GoesFirst() is null)
        {
            Console.WriteLine($"::notice title=the followers make way::{busy}");
            _ = Gh("run", "cancel", run, "--repo", repo);
            return 0;
        }
    }

    return 0;
}

int Silent(int hours)
{
    const string Title = "The upstream followers have not run";
    var limit = DateTimeOffset.UtcNow.AddHours(-hours);

    // A follower no run has looked for yet counts from the last change of the list it is on.
    if (Gh("api", $"{api}/commits?path=scripts/upstream/followers.json&per_page=1", "--jq", ".[0].commit.committer.date") is not { } listedAt
        || NotLooked(limit) is not { } missing)
    {
        Console.Error.WriteLine("silent: GitHub did not answer");
        return 1;
    }

    // The other one that asks may be the one that is switched off: nightly.yml and main's ci.yml each ask for both.
    var off = new[] { "upstream.yml", "upstream-follow.yml", "nightly.yml" }.Where(file => Gh("api", $"{api}/actions/workflows/{file}", "--jq", ".state")?.Trim() is { } state && state != "active").ToArray();
    var stuck = Followers().Where(name => WaitsSince(name) < DateTimeOffset.UtcNow.AddHours(-2 * hours)).ToArray();
    if (off.Length == 0 && stuck.Length == 0 && (missing.Count == 0 || DateTimeOffset.Parse(listedAt.Trim(), CultureInfo.InvariantCulture) > limit))
    {
        Console.WriteLine($"silent: {(missing.Count == 0 ? "every follower looked" : "the list is newer than that")} within {hours} hours");
        return Issue("--close", Title, "They look again.");
    }

    var body = Path.Combine(Path.GetTempPath(), $"upstream-silent-{Environment.ProcessId}.md");
    string[] said =
    [
        .. off.Length > 0 ? [$"Switched off. Switch on:\n\n```\n{string.Join('\n', off.Select(file => $"gh workflow enable {file} -R {repo}"))}\n```"] : Array.Empty<string>(),
        .. missing.Count > 0 ? [$"No look at their upstream for {hours} hours: {Names(missing)}. No run came, it was cancelled, or the upstream did not answer: `gh run list -R {repo} --workflow upstream.yml`."] : Array.Empty<string>(),
        .. stuck.Length > 0 ? [$"Something moved and has waited to land for {2 * hours} hours: {Names(stuck)}. Look at the `chain` and `land` jobs of the last runs."] : Array.Empty<string>(),
    ];
    File.WriteAllText(body, $"""
        {string.Join("\n\n", said)}

        <sub>Opened by `.github/workflows/nightly.yml` or `ci.yml`, which update this issue rather than opening another, and close it once every follower has looked.</sub>
        """);
    return Issue(Title, body);

    static string Names(IEnumerable<string> names) => string.Join(", ", names.Order(StringComparer.Ordinal).Select(static name => $"`{name}`"));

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
