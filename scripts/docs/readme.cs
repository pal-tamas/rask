#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// Writes a package's NUGET.md from its guide: the page whose /// comment stands in the package's own source, with the package's description and how to install it.
//   dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/readme.cs        (--check writes nothing and fails on a file that is not what the guide says)
// A package with guides gets its NUGET.md from the first of them in its group's order, with links to the others; one with none, from its description, the install line and a link to the docs.
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "Rask.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("No Rask.slnx above here.");
}

var check = args.Contains("--check");
var catalog = File.ReadAllText(Path.Combine(root, "src/Rask.Site/Features/Guides/CodePages.g.cs"));
var groupOrder = Regex.Match(catalog, "GroupOrder = \\[(?<list>[^\\]]*)\\]").Groups["list"].Value.Split(',').Select(static g => g.Trim().Trim('"')).ToList();
var guides = Regex.Matches(catalog, "\\((?<order>\\d+), new\\(\"(?<address>[a-z0-9-]+)\", \"(?<title>[^\"]*)\", \"(?<lead>[^\"]*)\", \"(?<group>[^\"]*)\".*?CodeFile = \"(?<file>[^\"]+)\"", RegexOptions.Singleline)
    .Select(m => (Address: m.Groups["address"].Value, Title: m.Groups["title"].Value, File: m.Groups["file"].Value, Order: int.Parse(m.Groups["order"].Value), Group: groupOrder.IndexOf(m.Groups["group"].Value) is var at and >= 0 ? at : groupOrder.Count))
    .Where(static p => p.File.StartsWith("src/", StringComparison.Ordinal))
    .GroupBy(static p => p.File.Split('/')[1], StringComparer.Ordinal)
    .ToDictionary(static g => g.Key, static g => g.OrderBy(static p => p.Group).ThenBy(static p => p.Order).ToList(), StringComparer.Ordinal);

var guidesByGroup = Regex.Matches(catalog, "\\((?<order>\\d+), new\\(\"(?<address>[a-z0-9-]+)\", \"(?<title>[^\"]*)\", \"(?<lead>[^\"]*)\", \"(?<group>[^\"]*)\"")
    .Select(static m => (Address: m.Groups["address"].Value, Title: m.Groups["title"].Value, GroupName: m.Groups["group"].Value, Order: int.Parse(m.Groups["order"].Value))).ToList();
var wrong = new List<string>();
foreach (var project in Directory.EnumerateDirectories(Path.Combine(root, "src")).Select(Path.GetFileName).Order(StringComparer.Ordinal))
{
    var readme = Path.Combine(root, "src", project!, "NUGET.md");
    var csproj = Path.Combine(root, "src", project!, project + ".csproj");
    if (!File.Exists(readme) || !File.Exists(csproj) || string.Equals(project, "Rask.Old", StringComparison.Ordinal))
    {
        continue;
    }

    var own = guides.GetValueOrDefault(project!) ?? [];
    var description = XDocument.Load(csproj).Descendants("Description").FirstOrDefault()?.Value.Trim() ?? "";
    var install = $"## Install\n\n```sh\ndotnet add package {project}\n```\n";
    string text;
    if (own.Count == 0)
    {
        text = $"<!-- Written by scripts/docs/readme.cs from the package's description. Edit that, not this file. -->\n# {project}\n\n{description}\n\n{install}\nThe documentation: https://rask.sh/docs/\n";
    }
    else
    {
        var body = File.ReadAllText(Path.Combine(root, "artifacts/docs/pages", own[0].Address + ".md")).ReplaceLineEndings("\n");
        body = Regex.Replace(body, "\\A# [^\\n]*\\n+", "");
        body = Regex.Replace(body, "\\]\\(components/([a-z0-9-]+)\\.md(#[^)]*)?\\)", m => $"](https://rask.sh/docs/components/{m.Groups[1].Value}/{m.Groups[2].Value})");
        body = Regex.Replace(body, "\\]\\((?:[a-z]+/)?([a-z0-9-]+)\\.md(#[^)]*)?\\)", m => $"](https://rask.sh/docs/{m.Groups[1].Value}/{m.Groups[2].Value})");
        var more = own.Count == 1 ? "" : "\n\nMore guides of this package:\n\n" + string.Join('\n', own.Skip(1).Select(static p => $"- [{p.Title}](https://rask.sh/docs/{p.Address}/)"));
        text = $"<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->\n# {project}\n\n{description}\n\n{body.TrimEnd()}{more}\n\n{install}\nThe whole guide: https://rask.sh/docs/{own[0].Address}/\n";
    }

    var written = File.Exists(readme) ? File.ReadAllText(readme).ReplaceLineEndings("\n") : "";
    if (!string.Equals(written, text, StringComparison.Ordinal))
    {
        if (check)
        {
            wrong.Add(project!);
        }
        else
        {
            File.WriteAllText(readme, text);
        }
    }
}

// The front pages: README.md and the NUGET.md of the repository, from the site's identity, the Introduction, the Counter that compiles and the guides' groups.
var identity = File.ReadAllText(Path.Combine(root, "src/Rask.Site.Frame/SiteIdentity.cs"));
var tagline = Regex.Match(identity, "Description =\\s*(?<text>(?:\"[^\"]*\"\\s*\\+?\\s*)+);").Groups["text"].Value;
tagline = string.Concat(Regex.Matches(tagline, "\"([^\"]*)\"").Select(static m => m.Groups[1].Value));
var intro = File.ReadAllText(Path.Combine(root, "artifacts/docs/pages/docs.md")).ReplaceLineEndings("\n");
var introBody = Regex.Replace(intro, "\\A# [^\\n]*\\n+", "").Replace("```console", "```bash", StringComparison.Ordinal);
var counter = File.ReadAllText(Path.Combine(root, "tests/Rask.Ui.Sample/CounterPage.cs")).ReplaceLineEndings("\n");
counter = counter[counter.IndexOf("[Route(", StringComparison.Ordinal)..];
counter = counter[..(counter.IndexOf("\n}\n", StringComparison.Ordinal) + 3)].Replace("CounterPage", "Counter", StringComparison.Ordinal);
var groups = new StringBuilder();
var first = groupOrder.FirstOrDefault() ?? "";
foreach (var group in groupOrder)
{
    var inGroup = guidesByGroup.Where(g => g.GroupName == group).OrderBy(static g => g.Order).ToList();
    if (inGroup.Count == 0)
    {
        continue;
    }

    if (group == first)
    {
        groups.Append('\n').Append(string.Join('\n', inGroup.Select(static g => $"- [{g.Title}](https://rask.sh/docs/{g.Address}/)"))).Append('\n');
        if (guidesByGroup.Where(g => g.GroupName == "Tutorial").OrderBy(static g => g.Order).FirstOrDefault() is { Address: { Length: > 0 } tutorial })
        {
            groups.Append($"- [The tutorial: a whole shop](https://rask.sh/docs/{tutorial}/)\n");
        }

        groups.Append("\nThe rest, by subject:\n\n");
    }
    else if (group != "Tutorial")
    {
        groups.Append($"- [{group}](https://rask.sh/docs/{inGroup[0].Address}/)\n");
    }
}

groups.Append("\n[All guides](https://rask.sh/docs/)\n");
var licence = File.ReadAllLines(Path.Combine(root, "LICENSE"));
var ending = $"\n## License\n\n{licence[0]}, {licence.First(static l => l.StartsWith("Copyright", StringComparison.Ordinal)).Replace("Copyright (c) ", "© ", StringComparison.Ordinal)}: see [LICENSE](LICENSE). To help, read [CONTRIBUTING](.github/CONTRIBUTING.md).\n";

// Every package there is, one line each: what `dotnet add package` takes, what it is, and where to read on.
var packages = new StringBuilder();
foreach (var project in Directory.EnumerateDirectories(Path.Combine(root, "src")).Select(Path.GetFileName).Order(StringComparer.Ordinal))
{
    var csproj = Path.Combine(root, "src", project!, project + ".csproj");
    if (!File.Exists(csproj))
    {
        continue;
    }

    var document = XDocument.Load(csproj);
    if (document.Descendants("IsPackable").Any(static e => string.Equals(e.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
    {
        continue;
    }

    var declared = document.Descendants("PackageId").FirstOrDefault()?.Value.Trim();
    var id = string.IsNullOrEmpty(declared) || declared.Contains('$', StringComparison.Ordinal) ? project! : declared;
    var about = document.Descendants("Description").FirstOrDefault()?.Value.Trim().ReplaceLineEndings(" ") ?? "";
    var stop = about.IndexOf(". ", StringComparison.Ordinal);
    about = stop > 0 ? about[..(stop + 1)] : about;
    var link = guides.GetValueOrDefault(project!) is { Count: > 0 } own ? $"https://rask.sh/docs/{own[0].Address}/" : "https://rask.sh/docs/";
    packages.Append($"- [`{id}`]({link}): {about}\n");
}

string Front(bool logo) =>
    (logo ? "<!-- Written by scripts/docs/readme.cs from the site's identity, the Introduction and the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs). Edit those. -->\n<div align=\"center\">\n\n<picture>\n  <source media=\"(prefers-color-scheme: dark)\" srcset=\"assets/rask-logo-dark.svg\">\n  <img alt=\"Rask\" src=\"assets/rask-logo.svg\" width=\"300\">\n</picture>\n\n### " + tagline + "\n\n**[Site ↗](https://rask.sh/)** · **[Docs ↗](https://rask.sh/docs/)**\n\n</div>\n\n"
        : "<!-- Written by scripts/docs/readme.cs from the site's identity, the Introduction and the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs). Edit those. -->\n# Rask\n\n" + tagline + "\n\n")
    + "Components are plain C# classes that return a tree of HTML from `Render()`: state is a field, and an event handler is a delegate.\n\n```csharp\n" + counter + "```\n\n"
    + introBody.TrimEnd() + "\n\n## Guides\n" + groups.ToString().TrimEnd() + "\n" + (logo ? "\n## Packages\n\nEvery package, with its description, is listed in [NUGET.md](NUGET.md).\n" : "\n## Packages\n\n" + packages) + (logo ? ending : ending.Replace("(LICENSE)", "(https://github.com/pal-tamas/rask/blob/main/LICENSE)", StringComparison.Ordinal).Replace("(.github/CONTRIBUTING.md)", "(https://github.com/pal-tamas/rask/blob/main/.github/CONTRIBUTING.md)", StringComparison.Ordinal));
foreach (var (file, text) in new[] { ("README.md", Front(true)), ("NUGET.md", Front(false)) })
{
    var path = Path.Combine(root, file);
    if (!string.Equals(File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : "", text, StringComparison.Ordinal))
    {
        if (check)
        {
            wrong.Add(file);
        }
        else
        {
            File.WriteAllText(path, text);
        }
    }
}

if (wrong.Count > 0)
{
    Console.Error.WriteLine($"Not what the guides say: {string.Join(", ", wrong)}. dotnet run scripts/docs/readme.cs");
    return 1;
}

return 0;
