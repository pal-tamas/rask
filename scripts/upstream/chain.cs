#:property PublishAot=false
// What the followers found, as one chain of commits on main: gated once, and landed by one push (upstream.yml).
//
//   dotnet run scripts/upstream/chain.cs        picks, in the registry's order, every follower that waits to land onto the main checked out here
//
// A follower that waits has a mark (upstream-waits/<follower>, scripts/upstream/watch.cs) and its commit on upstream/<follower>/<run>.
// Left out of the chain, and named as the ones to be followed each on its own (upstream-follow.yml):
//   - one whose issue is open: what it found was refused before, and would take the others down with it;
//   - one whose commit does not go onto the others': it is generated again on a main that has theirs.
//
// Writes names, apart (JSON lists), sha and base to GITHUB_OUTPUT. Needs git, gh, GH_TOKEN, GITHUB_REPOSITORY and a whole checkout of main.
using System.Diagnostics;
using System.Text.Json;

var root = Directory.GetCurrentDirectory();
using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "scripts/upstream/followers.json")));
var followers = registry.RootElement.GetProperty("followers").EnumerateArray().Select(static f => f.GetProperty("name").GetString()!).ToArray();

// "sha refs/heads/…" of each.
var refs = Must("git", "ls-remote", "--heads", "origin", "refs/heads/upstream/*", "refs/heads/upstream-waits/*").Split('\n', StringSplitOptions.RemoveEmptyEntries)
    .Select(static line => line.Split('\t')).Select(static parts => (Sha: parts[0], Name: parts[1]["refs/heads/".Length..])).ToArray();
var refused = Must("gh", "issue", "list", "--state", "open", "--limit", "200", "--json", "title", "--jq", ".[].title").Split('\n').ToHashSet(StringComparer.Ordinal);

// Every follower that adds a line to the changelog adds it at the same place, and both lines stand.
var attributes = Must("git", "rev-parse", "--git-path", "info/attributes").Trim();
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(attributes))!);
File.AppendAllText(attributes, "CHANGELOG.md merge=union\n");
Must("git", "config", "user.name", "github-actions[bot]");
Must("git", "config", "user.email", "41898282+github-actions[bot]@users.noreply.github.com");

var onto = Must("git", "rev-parse", "HEAD").Trim();
List<string> chained = [], apart = [];
foreach (var follower in followers.Where(name => refs.Any(r => r.Name == $"upstream-waits/{name}")))
{
    var found = refs.LastOrDefault(r => r.Name.StartsWith($"upstream/{follower}/", StringComparison.Ordinal));
    if (found.Sha is null)
    {
        continue;
    }

    Must("git", "fetch", "-q", "origin", found.Sha);
    if (refused.Contains($"Upstream: {follower} could not be followed"))
    {
        apart.Add(follower);
        Console.WriteLine($"{follower}: refused before, so it goes on its own");
    }
    else if (Run("git", "cherry-pick", found.Sha).Code == 0)
    {
        chained.Add(follower);
        Console.WriteLine($"{follower}: {Must("git", "show", "--shortstat", "--format=", "HEAD").Trim()}");
    }
    else
    {
        // Nothing of it is left on main (an empty pick), or it meets another's lines.
        var empty = Run("git", "diff", "--quiet", "HEAD").Code == 0;
        Must("git", "cherry-pick", empty ? "--skip" : "--abort");
        if (!empty)
        {
            apart.Add(follower);
        }

        Console.WriteLine(empty ? $"{follower}: main has it already" : $"{follower}: does not go onto the ones before it, so it goes on its own");
    }
}

var head = Must("git", "rev-parse", "HEAD").Trim();
if (Environment.GetEnvironmentVariable("GITHUB_OUTPUT") is { Length: > 0 } output)
{
    File.AppendAllLines(output, [$"names={Json(chained)}", $"apart={Json(apart)}", $"sha={(chained.Count > 0 ? head : "")}", $"base={onto}"]);
}

Console.WriteLine($"{chained.Count} in the chain, {apart.Count} on their own.");
return 0;

// By hand: a file-based app's serializer has no reflection. A follower's name is letters, digits and dashes.
static string Json(IEnumerable<string> names) => "[" + string.Join(",", names.Select(static name => $"\"{name}\"")) + "]";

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
