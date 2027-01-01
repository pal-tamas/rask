#:property PublishAot=false
// What the followers found, as one chain of commits on main: gated once, and landed by one push (upstream.yml).
//
//   dotnet run scripts/upstream/chain.cs -- make          picks, in the registry's order, every follower that waits to land onto the main checked out here
//   dotnet run scripts/upstream/chain.cs -- reds <run>    the gates that refused it, as the expression gates.yml's `only` takes
//   dotnet run scripts/upstream/chain.cs -- blame <run> <commits>
//                                                         who they refuse: those red on their own commit, or else the first one the chain is red with
//
// A follower that waits has a mark (upstream-waits/<follower>, scripts/upstream/watch.cs) and its commit on upstream/<follower>/<run>. One whose
// commit does not go onto the others' goes on waiting: it is generated again tomorrow, on a main that has theirs.
//
// Writes its answers to GITHUB_OUTPUT. Needs git, gh, GH_TOKEN, GITHUB_REPOSITORY and a whole checkout of main.
using System.Diagnostics;
using System.Text.Json;

var repo = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") ?? "";
switch (args)
{
    case ["make"]:
        Make();
        return 0;
    case ["reds", var run]:
        Put("reds", string.Join('|', Red(run).Where(static job => job.Under == "gates").Select(static job => AsPattern(job.Gate)).Distinct(StringComparer.Ordinal)));
        return 0;
    case ["blame", var run, var commits]:
        Blame(run, commits);
        return 0;
    default:
        Console.Error.WriteLine("usage: chain.cs make | reds <run> | blame <run> <commits>");
        return 2;
}

void Make()
{
    using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "scripts/upstream/followers.json")));
    var followers = registry.RootElement.GetProperty("followers").EnumerateArray().Select(static f => f.GetProperty("name").GetString()!).ToArray();

    // "sha refs/heads/…" of each.
    var refs = Must("git", "ls-remote", "--heads", "origin", "refs/heads/upstream/*", "refs/heads/upstream-waits/*").Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(static line => line.Split('\t')).Select(static parts => (Sha: parts[0], Name: parts[1]["refs/heads/".Length..])).ToArray();

    // Every follower that adds a line to the changelog adds it at the same place, and both lines stand.
    var attributes = Must("git", "rev-parse", "--git-path", "info/attributes").Trim();
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(attributes))!);
    File.AppendAllText(attributes, "CHANGELOG.md merge=union\n");
    Must("git", "config", "user.name", "github-actions[bot]");
    Must("git", "config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com");

    var onto = Head();
    List<(string Follower, string Own, string Chained)> chain = [];
    foreach (var follower in followers.Where(name => refs.Any(r => r.Name == $"upstream-waits/{name}")))
    {
        var found = refs.LastOrDefault(r => r.Name.StartsWith($"upstream/{follower}/", StringComparison.Ordinal));
        if (found.Sha is null)
        {
            continue;
        }

        Must("git", "fetch", "-q", "origin", found.Sha);
        if (Run("git", "cherry-pick", found.Sha).Code == 0)
        {
            chain.Add((follower, found.Sha, Head()));
            Console.WriteLine($"{follower}: {Must("git", "show", "--shortstat", "--format=", "HEAD").Trim()}");
        }
        else
        {
            // Nothing of it is left on main (an empty pick), or it meets another's lines.
            var empty = Run("git", "diff", "--quiet", "HEAD").Code == 0;
            Must("git", "cherry-pick", empty ? "--skip" : "--abort");
            Console.WriteLine(empty ? $"{follower}: main has it already" : $"{follower}: does not go onto the ones before it, so it waits for a main that has theirs");
        }
    }

    Put("names", "[" + string.Join(",", chain.Select(static c => $"\"{c.Follower}\"")) + "]");
    Put("commits", "[" + string.Join(",", chain.Select(static c => $$"""{"follower":"{{c.Follower}}","own":"{{c.Own}}","chained":"{{c.Chained}}"}""")) + "]");
    Put("sha", chain.Count > 0 ? chain[^1].Chained : "");
    Put("base", onto);
    Console.WriteLine($"{chain.Count} in the chain.");
}

// "alone" is a follower's own commit under the gates the chain failed, "beside" the chain up to it.
void Blame(string run, string commits)
{
    using var chain = JsonDocument.Parse(commits);
    var names = chain.RootElement.EnumerateArray().Select(static c => c.GetProperty("follower").GetString()!).ToArray();
    var red = Red(run);
    string[] alone = names.Length == 1 ? names : [.. names.Where(name => red.Any(job => job.Under == $"{name} alone"))];
    var beside = names.FirstOrDefault(name => red.Any(job => job.Under == $"{name} beside"));
    Put("alone", string.Join(' ', alone));
    Put("beside", alone.Length == 0 ? beside ?? "" : "");
    Put("before", alone.Length == 0 && beside is not null ? string.Join(' ', names.TakeWhile(name => name != beside)) : "");
    Console.WriteLine(alone.Length > 0 ? $"Refused on their own: {string.Join(", ", alone)}." : beside is not null ? $"{beside} is refused beside those before it." : "Nobody is refused a second time.");
}

// The run's red gates: "gates / unit 1/6", "tools alone / unit 1/6".
(string Under, string Gate)[] Red(string run) =>
    [.. Must("gh", "api", "--paginate", $"repos/{repo}/actions/runs/{run}/jobs?per_page=100", "--jq", """.jobs[] | select(.conclusion == "failure") | .name""")
        .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static name => name.Split(" / ", 2)).Where(static parts => parts.Length == 2).Select(static parts => (parts[0], parts[1]))];

// A gate's name holds + and /: what is neither a letter nor a digit is any sign.
static string AsPattern(string gate) => "^" + string.Concat(gate.Select(static sign => char.IsAsciiLetterOrDigit(sign) ? sign : '.')) + "$";

static string Head() => Must("git", "rev-parse", "HEAD").Trim();

static void Put(string name, string value)
{
    Console.WriteLine($"{name}={value}");
    if (Environment.GetEnvironmentVariable("GITHUB_OUTPUT") is { Length: > 0 } output)
    {
        File.AppendAllLines(output, [$"{name}={value}"]);
    }
}

static string Must(string file, params string[] arguments)
{
    var (code, said) = Run(file, arguments);
    return code == 0 ? said : throw new InvalidOperationException($"{file} {string.Join(' ', arguments)} ended with {code}");
}

static (int Code, string Said) Run(string file, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true })!;
    var said = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return (process.ExitCode, said);
}
