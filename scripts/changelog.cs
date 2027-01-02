#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// The body of CHANGELOG.md's [Unreleased] section (or of one release) out of the commits, which are Conventional already.
//   dotnet run scripts/changelog.cs [<from>] [<to>] [--write]
// <from> is the last tag `v*` unless named, <to> is HEAD. `feat` is Added, `fix` and `perf` Fixed, `!` or a BREAKING CHANGE: footer is **BREAKING**, the scope `security`
// is Security; the subject is the line, and the footer `BREAKING CHANGE:` (or a `Changelog:` trailer) says what to write instead. `chore`, `ci`, `test`, `docs`, `build`,
// `style` and `refactor` do not appear: a commit that should not be in the changelog says so by its type. Without --write the section goes to the output.
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

var root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "Rask.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("No Rask.slnx above here.");
}

var named = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || args[i - 1] != "--out")).ToList();
// Where the generated lines begin: the commit CHANGELOG.md names in `<!-- changelog.cs: generated from SHA -->`. What is before it is written by hand and stays as it is.
var marker = Regex.Match(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")), "<!-- changelog\\.cs: generated from (?<sha>[0-9a-f]{7,40}) -->", RegexOptions.None, TimeSpan.FromSeconds(1));
var from = named.Count > 0 ? named[0] : marker.Success ? marker.Groups["sha"].Value : Git("tag --list v* --sort=-v:refname").Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
var range = from is null ? (named.Count > 1 ? named[1] : "HEAD") : $"{from}..{(named.Count > 1 ? named[1] : "HEAD")}";
var log = Git($"log --no-merges --format=%H%x1f%s%x1f%b%x1e {range}");
var head = new Regex(@"^(?<type>[a-z]+)(\((?<scope>[^)]*)\))?(?<bang>!)?: (?<text>.+)$", RegexOptions.None, TimeSpan.FromSeconds(1));
var sections = new SortedDictionary<int, (string Name, List<string> Lines)>
{
    [0] = ("Security", []), [1] = ("Added", []), [2] = ("Fixed", []),
};
foreach (var commit in log.Split('\u001e', StringSplitOptions.RemoveEmptyEntries).Select(static c => c.Trim('\n')))
{
    var parts = commit.Split('\u001f');
    if (parts.Length < 3 || head.Match(parts[1]) is not { Success: true } m)
    {
        continue;
    }

    var (type, scope, text, body) = (m.Groups["type"].Value, m.Groups["scope"].Value, m.Groups["text"].Value, parts[2]);
    var breaking = m.Groups["bang"].Success || body.Contains("BREAKING CHANGE:", StringComparison.Ordinal);
    var instead = Regex.Match(body, @"^(BREAKING CHANGE|Changelog): (?<say>.+)$", RegexOptions.Multiline) is { Success: true } s ? " " + s.Groups["say"].Value.Trim() : "";
    var section = scope == "security" ? 0 : type == "feat" ? 1 : type is "fix" or "perf" ? 2 : breaking ? 2 : -1;
    if (section >= 0)
    {
        sections[section].Lines.Add($"- {(breaking ? "**BREAKING** " : "")}{text}{(text.EndsWith('.') ? "" : ".")}{instead}");
    }
}

var result = new StringBuilder();
foreach (var (name, lines) in sections.Values.Where(static s => s.Lines.Count > 0))
{
    result.Append("### ").Append(name).Append('\n').Append(string.Join('\n', lines.Distinct(StringComparer.Ordinal))).Append("\n\n");
}

var outAt = Array.IndexOf(args, "--out");
if (outAt >= 0)
{
    // The site's page: what the commits say since the switch, and where the older lines are.
    var page = "# Changelog\n\nWhat changed, written from the commits since the hand-written lines of [CHANGELOG.md](https://github.com/pal-tamas/rask/blob/main/CHANGELOG.md) ended. A line that breaks a call site starts with **BREAKING** and says what to write instead.\n\n## Unreleased\n\n"
        + (result.Length == 0 ? "Nothing yet.\n" : result.ToString().Replace("### ", "### ", StringComparison.Ordinal).TrimEnd() + "\n");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[outAt + 1]))!);
    var existing = File.Exists(args[outAt + 1]) ? File.ReadAllText(args[outAt + 1]) : "";
    if (!string.Equals(existing, page, StringComparison.Ordinal))
    {
        File.WriteAllText(args[outAt + 1], page);
    }
}
else if (args.Contains("--write"))
{
    var path = Path.Combine(root, "CHANGELOG.md");
    var file = File.ReadAllText(path);
    var at = file.IndexOf("## [Unreleased]", StringComparison.Ordinal);
    var next = file.IndexOf("\n## [", at + 1, StringComparison.Ordinal);
    File.WriteAllText(path, file[..at] + "## [Unreleased]\n\n" + result.ToString().TrimEnd() + "\n" + (next < 0 ? "" : "\n" + file[(next + 1)..]));
}
else
{
    Console.Write(result);
}

string Git(string arguments)
{
    using var process = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = root, RedirectStandardOutput = true })!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return output.TrimEnd();
}
