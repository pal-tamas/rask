#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// Writes a package's NUGET.md from its guide: the page whose /// comment stands in the package's own source, with the package's description and how to install it.
//   dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/readme.cs        (--check writes nothing and fails on a file that is not what the guide says)
// A package with guides gets its NUGET.md from the first of them in its group's order, with links to the others; one with none, from its description, the install line and a link to the docs.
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

if (wrong.Count > 0)
{
    Console.Error.WriteLine($"Not what the guides say: {string.Join(", ", wrong)}. dotnet run scripts/docs/readme.cs");
    return 1;
}

return 0;
