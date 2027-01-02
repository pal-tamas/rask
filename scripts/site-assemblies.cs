// What the published site carries in its app: the assemblies its page names must be the ones scripts/site-assemblies.txt lists, and the kit's
// assembly must not hold the Markdown of its pages. Run from the repository root after a publish; red when a library comes back that a reader
// was meant not to download (Markdig came back once, with the Markdown of every kit page, because the kit was not told that the text is fetched).
//
//   dotnet run scripts/site-assemblies.cs -- [src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot]

using System.Text.RegularExpressions;

var root = args.Length > 0 ? args[0] : "src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot";
var allowed = File.ReadAllLines("scripts/site-assemblies.txt").Where(static line => line.Length > 0 && line[0] != '#').ToHashSet(StringComparer.Ordinal);

var page = File.ReadAllText(Path.Combine(root, "index.html"));
var boot = Regex.Match(page, @"dotnet\.[a-z0-9]{10}\.js", RegexOptions.None, TimeSpan.FromSeconds(2)).Value;
if (boot.Length == 0)
{
    Console.Error.WriteLine($"site-assemblies: {root}/index.html names no dotnet.<hash>.js, so there is no list of assemblies to read.");
    return 1;
}

var script = File.ReadAllText(Path.Combine(root, "_framework", boot));
var carried = Regex.Matches(script, @"([A-Za-z0-9_.-]+)\.[a-z0-9]{10}\.wasm", RegexOptions.None, TimeSpan.FromSeconds(2))
    .Select(static m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
var problems = new List<string>();
problems.AddRange(carried.Except(allowed).Order(StringComparer.Ordinal).Select(static name => $"{name} is carried and is not on scripts/site-assemblies.txt. If it is meant to ship, add its name (no version, no fingerprint) to that file with a line saying what brings it in; if not, find what references it and leave that out of the app."));
problems.AddRange(allowed.Except(carried).Order(StringComparer.Ordinal).Select(static name => $"{name} is on scripts/site-assemblies.txt and is not carried any more: take it off the list, and say in the commit what made it go."));

var kit = Directory.GetFiles(Path.Combine(root, "_framework"), "Rask.Site.Kit.*.wasm").Select(static file => (file, Name: Path.GetFileName(file)))
    .Where(f => script.Contains(f.Name, StringComparison.Ordinal)).Select(static f => f.file).FirstOrDefault();
if (kit is not null && File.ReadAllBytes(kit).AsSpan().IndexOf("kit/accordion.md"u8) >= 0)
{
    problems.Add("Rask.Site.Kit carries the Markdown of its pages: the build was not told that the pages' text is fetched (src/Rask.Site/DocPages.targets and the kit's csproj).");
}

foreach (var problem in problems)
{
    Console.Error.WriteLine("site-assemblies: " + problem);
}

Console.WriteLine($"site-assemblies: {carried.Count} assemblies in {boot}, {problems.Count} problem(s).");
return problems.Count == 0 ? 0 : 1;
