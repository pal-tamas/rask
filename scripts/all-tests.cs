#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// Every test project of one commit, built with the analyzers and run from a clean clone, without stopping at the first red: what fails is told at once,
// where CI tells one red a push. For before a big change goes up. It is no gate, and CI still says what this leaves out (below).
//
//   dotnet run scripts/all-tests.cs                       the commit checked out here; what is not committed is not tested
//   dotnet run scripts/all-tests.cs -- <commit>           another one
//     --only <regex>                                      the projects and script tests whose name it matches
//     --build-with "<command>"                            builds through this command, which gets the folder and the arguments of `dotnet build` after it
//     --keep                                              keeps the clone when everything is green; a red one is always kept, its logs in all-tests/
//
// The clone is made under the home folder. On macOS /tmp is a link, and a compiler called through it doesn't find .editorconfig.

using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

XNamespace trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
const string Site = "src/Rask.Site/Rask.Site.csproj";
var hang = TimeSpan.FromMinutes(20); // a suite without an end is a finding, and the rest still runs

// What cannot run on any machine as it is.
(string Pattern, string Why)[] leftOut =
[
    ("Rask.Providers.E2E.Tests|Rask.Postgres.Tests|Rask.SqlServer.Tests", "needs the database servers"),
    ("Rask.Cli.E2E.Tests", "packs every package and builds apps from them: scripts/run-cli-build-e2e.sh"),
];

string? commit = null, only = null, buildWith = null;
var keep = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--only": only = args[++i]; break;
        case "--build-with": buildWith = args[++i]; break;
        case "--keep": keep = true; break;
        default: commit = args[i]; break;
    }
}

var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var here = (await Output(".", "git", "rev-parse", "--show-toplevel")).Trim();
var sha = (await Output(here, "git", "rev-parse", "--verify", (commit ?? "HEAD") + "^{commit}")).Trim();
if (sha.Length != 40)
{
    Console.Error.WriteLine($"all-tests: {commit} names no commit of {here}.");
    return 2;
}

var clone = Path.Combine(home, ".cache", "rask-all-tests", $"{sha[..9]}-{DateTime.Now:MMdd-HHmmss}");
var logs = Path.Combine(clone, "all-tests");
await Must(here, "git", "clone", "--quiet", "--no-checkout", here, clone);
await Must(clone, "git", "checkout", "--quiet", "--detach", sha);
Directory.CreateDirectory(logs);
Console.WriteLine($"{sha[..9]} in {clone}");

var wanted = only is null ? null : new Regex(only, RegexOptions.None, TimeSpan.FromSeconds(1));
var solution = await File.ReadAllTextAsync(Path.Combine(clone, "Rask.slnx"));
var all = Directory.GetFiles(Path.Combine(clone, "tests"), "*.Tests.csproj", SearchOption.AllDirectories)
    .Select(file => Path.GetRelativePath(clone, file).Replace('\\', '/'))
    .Where(file => solution.Contains(file, StringComparison.Ordinal) && wanted?.IsMatch(file) is not false)
    .Order(StringComparer.Ordinal).ToList();
var rows = new List<Row>();
foreach (var project in all.ToList())
{
    if (leftOut.FirstOrDefault(rule => Regex.IsMatch(Name(project), $"^({rule.Pattern})$", RegexOptions.None, TimeSpan.FromSeconds(1))) is { Why: { } why })
    {
        all.Remove(project);
        rows.Add(new(Name(project), 0, 0, "left out: " + why));
    }
}

// What the browser journeys open is published first, as their gates do it.
string[] noAnalyzers = ["-p:RunAnalyzers=false", "-p:WasmBuildNative=false"];
if (all.Exists(static project => project.Contains("Rask.DevTools.E2E", StringComparison.Ordinal)))
{
    await Build("tests/Rask.DevTools.Fixture.Wasm/Rask.DevTools.Fixture.Wasm.csproj", ["-t:Publish", "-c", "Debug", "-p:RaskDevToolsFixtureUi=true", .. noAnalyzers]);
    await Build("tests/Rask.DevTools.E2E.Tests/Rask.DevTools.E2E.Tests.csproj", ["-c", "Debug", "-p:RunAnalyzers=false"]);
}

if (all.Exists(static project => project.Contains("Rask.Wasm.E2E", StringComparison.Ordinal)))
{
    foreach (var fixture in Directory.GetDirectories(Path.Combine(clone, "tests"), "Rask.Wasm.Fixture.*").Select(Path.GetFileName).Order(StringComparer.Ordinal))
    {
        await Build($"tests/{fixture}/{fixture}.csproj", ["-t:Publish", "-c", "Release", "-p:RunAnalyzers=false"]);
    }
}

if (all.Exists(static project => project.Contains("Rask.Site.E2E", StringComparison.Ordinal)))
{
    await Build(Site, ["-t:Publish", "-c", "Release", .. noAnalyzers]);
}

if (all.Count > 0)
{
    // The browser half of Rask.Wasm writes the scripts its tests read, and nothing else here builds it.
    await Build("src/Rask.Wasm/Rask.Wasm.csproj", ["-c", "Release"]);
    await File.WriteAllTextAsync(Path.Combine(clone, "all-tests.slnf"), JsonSerializer.Serialize(new { solution = new { path = "Rask.slnx", projects = all } }));
    await Build("all-tests.slnf", ["-c", "Release"]);
}

await Browser();
foreach (var project in all)
{
    await Test(project);
}

foreach (var script in Directory.GetFiles(Path.Combine(clone, "scripts", "tests"), "*.test.sh").Order(StringComparer.Ordinal))
{
    var name = Path.GetRelativePath(clone, script).Replace('\\', '/');
    if (wanted?.IsMatch(name) is not false)
    {
        await Script(name, "bash", name);
    }
}

if (wanted is null)
{
    await Script("scripts/format.cs", "dotnet", "run", "scripts/format.cs");
    await Script("scripts/docs/pages.cs", "dotnet", "run", "scripts/docs/pages.cs", "--", "artifacts/docs");
    await Script("scripts/docs/readme.cs", "dotnet", "run", "scripts/docs/readme.cs", "--", "--check");
}

if (rows.Count == 0)
{
    Console.Error.WriteLine($"Nothing matches --only {only}. It is held against a path, such as tests/Rask.Core.Tests/Rask.Core.Tests.csproj.");
    return 2;
}

// The reds last, where the eye is when it ends.
var red = rows.Where(static row => row.IsRed).ToList();
var wide = rows.Max(static row => row.Name.Length);
Console.WriteLine($"\n{"project".PadRight(wide)}  passed  failed  what fails");
foreach (var row in rows.OrderBy(static row => row.IsRed).ThenBy(static row => row.Name, StringComparer.Ordinal))
{
    Console.WriteLine($"{row.Name.PadRight(wide)}  {row.Passed,6}  {row.Failed,6}  {row.Said.Replace("\n", "\n" + new string(' ', wide + 18), StringComparison.Ordinal)}");
}

Console.WriteLine(red.Count == 0 ? "\nNothing is red." : $"\n{red.Count} red. The logs: {logs}");
if (red.Count == 0 && !keep)
{
    Directory.Delete(clone, recursive: true);
}

return red.Count == 0 ? 0 : 1;

static string Name(string project) => Path.GetFileNameWithoutExtension(project);

async Task Build(string project, string[] arguments)
{
    string[] shared = ["-p:MinVerSkip=true", "--nologo", "-v", "q"];
    var log = Path.Combine(logs, $"build-{Name(project)}.log");
    var through = buildWith?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var exit = through is null
        ? await Run(clone, log, null, "dotnet", ["build", project, .. shared, .. arguments])
        : await Run(home, log, null, through[0], [.. through[1..], clone, project, .. shared, .. arguments]);
    Console.WriteLine($"{(exit == 0 ? "built" : "RED  ")}  {project}");
    if (exit != 0)
    {
        // One row a project that does not compile; the ones over it are red by their tests not being there.
        var errors = File.ReadLines(log).Where(static line => line.Contains(": error ", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList();
        rows.Add(new($"build {Name(project)}", 0, Math.Max(1, errors.Count), Short(errors.FirstOrDefault()?.Replace(clone + "/", "", StringComparison.Ordinal) ?? $"see {log}")));
    }
}

async Task Test(string project)
{
    var name = Name(project);
    var configuration = name == "Rask.DevTools.E2E.Tests" ? "Debug" : "Release"; // the devtools are there in no other
    var folder = Path.GetDirectoryName(project)!;
    var dll = Path.Combine(clone, folder, "bin", configuration, "net11.0", name + ".dll");
    if (!File.Exists(dll))
    {
        Say(new(name, 0, 1, "was not built"));
        return;
    }

    var results = Path.Combine(logs, name + ".trx");
    var exit = await Run(clone, Path.Combine(logs, name + ".log"), hang, "dotnet", ["test", project, "--no-build", "-c", configuration, "--logger", $"trx;LogFileName={results}"]);
    if (exit is null || !File.Exists(results))
    {
        Say(new(name, 0, 1, exit is null ? $"did not end in {hang.TotalMinutes:0} minutes" : $"gave no results: {Path.Combine(logs, name + ".log")}"));
        return;
    }

    var run = XDocument.Load(results);
    var counters = run.Descendants(trx + "Counters").First();
    var failed = run.Descendants(trx + "UnitTestResult").Where(static test => (string?)test.Attribute("outcome") == "Failed").ToList();
    // One line a test, however many cases of it failed: a suite's second cause would hide behind its first.
    string[] causes =
    [
        .. failed.GroupBy(static test => Regex.Match((string)test.Attribute("testName")!, @"[^.(]+\.[^.(]+(?=\(|$)", RegexOptions.None, TimeSpan.FromSeconds(1)).Value)
            .Select(test => Short($"{test.Key}{(test.Count() > 1 ? $" ({test.Count()} cases)" : "")}: {test.First().Descendants(trx + "Message").FirstOrDefault()?.Value.Trim()}")),
    ];
    var passed = (int)counters.Attribute("passed")!;
    Say(new(name, passed, Math.Max(failed.Count, exit == 0 ? 0 : 1), (causes, exit, passed) switch
    {
        ([], not 0, _) => $"ended with {exit}",
        ([], _, 0) => $"ran nothing: {(int)counters.Attribute("total")!} tests, all skipped", // green, and it must not look like a proof
        _ => string.Join('\n', causes),
    }));
}

async Task Script(string name, string command, params string[] arguments)
{
    var log = Path.Combine(logs, Path.GetFileName(name) + ".log");
    var exit = await Run(clone, log, hang, command, arguments);
    string[] said = exit == 0 ? [] : File.ReadAllLines(log);
    var fault = exit == 0 ? "" : said.FirstOrDefault(static line => line.TrimStart().StartsWith("FAIL", StringComparison.Ordinal))
        ?? said.FirstOrDefault(static line => line.Contains("error", StringComparison.OrdinalIgnoreCase)) ?? $"ended with {exit?.ToString() ?? "no end"}";
    Say(new(name, exit == 0 ? 1 : 0, exit == 0 ? 0 : 1, Short(fault)));
}

void Say(Row row)
{
    rows.Add(row);
    Console.WriteLine($"{(row.IsRed ? "RED  " : "green")}  {row.Name}  {row.Passed} passed, {row.Failed} failed  {row.Said.Split('\n')[0]}");
}

// The browser the journeys drive, by the Playwright each of them was built with.
async Task Browser()
{
    var driver = Directory.Exists(Path.Combine(clone, "tests"))
        ? Directory.EnumerateDirectories(Path.Combine(clone, "tests"), ".playwright", SearchOption.AllDirectories).FirstOrDefault(static folder => Directory.Exists(Path.Combine(folder, "node")))
        : null;
    var node = driver is null ? null : Directory.EnumerateFiles(Path.Combine(driver, "node"), "node*", SearchOption.AllDirectories).FirstOrDefault(static file => Path.GetFileNameWithoutExtension(file) == "node");
    if (node is not null)
    {
        await Run(clone, Path.Combine(logs, "browser.log"), hang, node, [Path.Combine(driver!, "package", "cli.js"), "install", "chromium"]);
    }
}

static string Short(string text)
{
    var line = Regex.Replace(text, @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)).Trim();
    return line.Length <= 200 ? line : line[..199] + "…";
}

// Its exit code, or null when it did not end in time and was ended.
static async Task<int?> Run(string folder, string log, TimeSpan? limit, string command, string[] arguments)
{
    var start = new ProcessStartInfo(command, arguments) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
    if (arguments.Any(static argument => argument.EndsWith("Rask.DevTools.E2E.Tests.csproj", StringComparison.Ordinal)))
    {
        start.Environment["DOTNET_MODIFIABLE_ASSEMBLIES"] = "debug"; // as `dotnet watch` sets it: one of these journeys asks for it
    }

    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    using var process = Process.Start(start)!;
    await using var written = TextWriter.Synchronized(new StreamWriter(log));
    process.OutputDataReceived += (_, line) => written.WriteLine(line.Data);
    process.ErrorDataReceived += (_, line) => written.WriteLine(line.Data);
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    using var ends = new CancellationTokenSource(limit ?? Timeout.InfiniteTimeSpan);
    try
    {
        await process.WaitForExitAsync(ends.Token);
        return process.ExitCode;
    }
    catch (OperationCanceledException)
    {
        process.Kill(entireProcessTree: true);
        return null;
    }
}

static async Task<string> Output(string folder, string command, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(command, arguments) { WorkingDirectory = folder, RedirectStandardOutput = true })!;
    var said = await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();
    return process.ExitCode == 0 ? said : "";
}

static async Task Must(string folder, string command, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(command, arguments) { WorkingDirectory = folder })!;
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
    {
        Environment.Exit(process.ExitCode);
    }
}

internal sealed record Row(string Name, int Passed, int Failed, string Said)
{
    public bool IsRed => Failed > 0;
}
