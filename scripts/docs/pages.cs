#!/usr/bin/env -S dotnet run
#:package Microsoft.CodeAnalysis.CSharp
#:property PublishAot=false
#:include parts.cs
// Writes the documentation's pages from the code: one for every type of src/, or method of one, whose /// comment has a <page>, and one for every
// lesson, a folder of tests/Rask.Tutorial.Tests whose files are an app's own and whose /* */ comments are the text between them.
//   dotnet run scripts/docs/pages.cs <out dir>
// The site's build runs it (src/Rask.Site/DocPages.targets). <out dir> gets pages/{address}.md and sources.txt (the files the pages
// are in, whose git dates are the pages'); the site gets their entries of its catalog, CodePages.g.cs.
// The pages of the kit's components (an address that begins with /) are made the same way, into components/{name}.md and Rask.Site.Kit/KitPages.g.cs:
// the generator of the kit writes their comments (scripts/shadcn/generate.cs), a page adds up those of a component's parts.
// While docs/{address}.md still holds what has not moved into the code, it follows the page's own text.
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const string Site = "https://rask.sh/docs/";
const string Origin = "https://rask.sh";
const string Lessons = "tests/Rask.Tutorial.Tests";

var root = Directory.GetCurrentDirectory();
var output = Directory.CreateDirectory(args is [var dir, ..] ? dir : "artifacts/docs").FullName;
var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse, preprocessorSymbols: ["NET11_0"]);
var problems = new List<string>();

var texts = Directory.EnumerateDirectories(Path.Combine(root, "src")).SelectMany(Sources)
    .Select(file => (File: Path.GetRelativePath(root, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
    .OrderBy(static source => source.File, StringComparer.Ordinal).ToList();

// The options an app sets in appsettings.json: <settings section="Rask:Cache" page="cache" /> on their class.
var settings = texts.Where(static s => s.Text.Contains("/// <settings ", StringComparison.Ordinal)).SelectMany(s => SettingsIn(s.File, s.Text))
    .OrderBy(static s => s.Section, StringComparer.Ordinal).ToList();
foreach (var bound in texts.SelectMany(static s => Regex.Matches(s.Text, @"AddRaskOptions(?:<\w+>)?\(\s*""(Rask:\w+)""").Select(m => (s.File, Section: m.Groups[1].Value)))
             .Where(bound => settings.All(s => s.Section != bound.Section)))
{
    problems.Add($"{bound.File}: {bound.Section} is read, and no options class says <settings section=\"{bound.Section}\" page=\"…\" />.");
}

var every = texts.Where(static s => s.Text.Contains("/// <page ", StringComparison.Ordinal)).SelectMany(s => PagesIn(s.File, s.Text)).ToList();
var pages = every.Where(static p => !p.IsComponent && !p.IsIndex).ToList();
var index = every.FirstOrDefault(static p => p.IsIndex);
var components = every.Where(static p => p.IsComponent).OrderBy(static p => p.Name, StringComparer.Ordinal).ToList();
var kit = new PartsCode(texts.Where(static s => s.File.StartsWith("src/Rask.Ui/", StringComparison.Ordinal) || s.File.StartsWith("src/Rask.Site.Kit/", StringComparison.Ordinal))
    .OrderBy(static s => !s.File.Contains("/Generated/", StringComparison.Ordinal)).Select(static s => s.Text), problems);
foreach (var twice in every.GroupBy(static p => p.Address, StringComparer.Ordinal).Where(static g => g.Count() > 1))
{
    problems.Add($"{string.Join(" and ", twice.Select(static p => p.File))} are both the page \"{twice.Key}\".");
}

// The tool's commands, in the order its help lists them.
var tool = texts.Where(static s => s.File.StartsWith("src/Rask.Cli/", StringComparison.Ordinal)).ToList();
var router = tool.Single(static s => s.File.EndsWith("/CliApplication.cs", StringComparison.Ordinal)).Text;
var commands = tool.SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
    .Where(static t => t.BaseList?.Types.Any(static b => b.Type.ToString() is "CliCommand") == true)
    .OrderBy(t => router.IndexOf($"new {t.Identifier.Text}(", StringComparison.Ordinal))
    .Select(t => new Command(Said(t, "Name")[0], Said(t, "Summary")[0], t, pages.FirstOrDefault(p => p.Name == t.Identifier.Text)?.Address)).ToList();

var byType = pages.ToLookup(static p => p.Name, StringComparer.Ordinal);
var entries = pages.Select(p => new Entry(p.Address, p.File, p.Page, OfType(p)))
    .Concat(Directory.EnumerateDirectories(Path.Combine(root, Lessons)).Where(static f => !IsBuilt(f)).Order(StringComparer.Ordinal)
        .SelectMany(OfLesson))
    .DistinctBy(static e => e.Address).ToList();
var written = entries.ToDictionary(static e => e.Address, e => e.Text + Rest(e.Address), StringComparer.Ordinal);
if (index is not null)
{
    // The Introduction, at /docs itself: its text is written as pages/docs.md, which the site draws and publishes as /docs.md, and is no guide of the catalog.
    written["docs"] = OfType(index);
}

entries.ForEach(CheckLinks);
foreach (var place in entries.GroupBy(static e => (Group: e.Said("group"), Order: e.Said("order"))).Where(static p => p.Count() > 1))
{
    problems.Add($"{string.Join(" and ", place.Select(static e => e.File))} both ask for place {place.Key.Order} of \"{place.Key.Group}\".");
}

var groupLines = entries.Where(static e => e.Said("groups") is not null).ToList();
if (groupLines.Count != 1)
{
    problems.Add($"Exactly one page says the order of the groups, in a groups=\"A, B, C\" of its <page>; {groupLines.Count} do. A group it does not name stands at the end, by the alphabet.");
}

var drawn = components.ToDictionary(static p => p.Name, p => p.Name == PageOfCode.Front ? OfType(p) : OfParts(p, p.Said("parts")?.Split(' ') ?? []), StringComparer.Ordinal);
foreach (var page in components)
{
    foreach (var gone in Regex.Matches(drawn[page.Name], @"\]\(([\w-]+)\.md\)").Select(static m => m.Groups[1].Value).Where(name => !drawn.ContainsKey(name)))
    {
        problems.Add($"{page.File}: {Origin}/docs/components/{gone}/ is no page.");
    }
}

var catalog = Catalog();
var kitCatalog = KitCatalog();
if (problems.Count > 0)
{
    // In the shape MSBuild reads as an error of the build that runs this.
    problems.ForEach(static p => Console.WriteLine($"docs : error DOCS001: {p}"));
    return 1;
}

SaveAll("pages", written);
SaveAll("components", drawn);
Save(Path.Combine(root, "src/Rask.Site/Features/Guides/CodePages.g.cs"), catalog);
Save(Path.Combine(root, "src/Rask.Site.Kit/KitPages.g.cs"), kitCatalog);
Save(Path.Combine(output, "sources.txt"), string.Concat(entries.Select(static e => e.File).Distinct(StringComparer.Ordinal).Select(static f => f + "\n")));
Console.WriteLine($"{written.Count} page(s) from the code, and {drawn.Count} of the kit's.");
return 0;

void SaveAll(string kind, Dictionary<string, string> all)
{
    var folder = Directory.CreateDirectory(Path.Combine(output, kind)).FullName;
    foreach (var old in Directory.EnumerateFiles(folder, "*.md").Where(f => !all.ContainsKey(Path.GetFileNameWithoutExtension(f))))
    {
        File.Delete(old);
    }

    foreach (var (name, markdown) in all)
    {
        Save(Path.Combine(folder, name + ".md"), markdown);
    }
}

// What a build leaves beside the files it was made from.
static bool IsBuilt(string folder) => Path.GetFileName(folder) is "bin" or "obj";

static IEnumerable<string> Sources(string folder)
{
    if (IsBuilt(folder) || Path.GetFileName(folder) is "wwwroot" or "node_modules")
    {
        return [];
    }

    // What a build writes is no source; what a generator of ours wrote and the repository holds is, in its own folder.
    return Directory.EnumerateFiles(folder, "*.cs").Where(f => !f.EndsWith(".g.cs", StringComparison.Ordinal) || Path.GetFileName(folder) is "Generated")
        .Concat(Directory.EnumerateDirectories(folder).SelectMany(Sources));
}

IEnumerable<PageOfCode> PagesIn(string file, string text)
{
    foreach (var member in CSharpSyntaxTree.ParseText(text, options).GetRoot().DescendantNodes()
                 .Where(static n => n is TypeDeclarationSyntax or MethodDeclarationSyntax))
    {
        if (Comment(member, file) is not { } comment || comment.Element("page") is not { } page)
        {
            continue;
        }

        if (!Says(file, page, page.Attribute("address")?.Value.StartsWith('/') == true ? ["address", "title", "search"] : ["address", "title", "group", "order", "search"]))
        {
            continue;
        }

        if (comment.Element("summary") is null)
        {
            problems.Add($"{file}: a page begins with its <summary>.");
            continue;
        }

        yield return new PageOfCode(page.Attribute("address")!.Value, file,
            member is MethodDeclarationSyntax method ? method.Identifier.Text : ((TypeDeclarationSyntax)member).Identifier.Text,
            member.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().First(), comment, page);
    }
}

IEnumerable<Settings> SettingsIn(string file, string text) =>
    from type in CSharpSyntaxTree.ParseText(text, options).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
    let comment = Comment(type, file)
    let settings = comment?.Element("settings")
    where settings is not null && Says(file, settings, "section", "page")
    where settings.Attribute("file") is not null || Says(file, settings, "says")
    select new Settings(settings.Attribute("section")!.Value, settings.Attribute("page")!.Value, settings.Attribute("says")?.Value ?? "", settings.Attribute("file")?.Value, file, type, comment);

bool Says(string file, XElement page, params string[] names)
{
    var missing = names.Where(name => page.Attribute(name) is null).ToList();
    if (missing.Count > 0)
    {
        problems.Add($"{file}: <{page.Name}> says no {string.Join(", ", missing)}.");
    }

    return missing.Count == 0;
}

// ---- A lesson: files an app has, with the text between their parts ----

// The folder is the page's address. The first file's first comment begins with the <page>, whose `files` names them all in the
// order they are read.
IEnumerable<Entry> OfLesson(string folder)
{
    var files = Directory.EnumerateFiles(folder, "*.cs").ToDictionary(static f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal);
    var named = Path.GetRelativePath(root, folder).Replace('\\', '/');
    var element = files.Values.Select(static f => Regex.Match(File.ReadAllText(f), @"\A/\*\s*(<page .*?/>)", RegexOptions.Singleline))
        .Where(static m => m.Success).Select(static m => XElement.Parse(m.Groups[1].Value)).SingleOrDefault();
    if (element is null)
    {
        problems.Add($"{named}: one of its files begins with /* <page … />.");
        yield break;
    }

    if (!Says(named, element, "title", "group", "order", "search", "files"))
    {
        yield break;
    }

    var order = element.Attribute("files")!.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (!order.ToHashSet(StringComparer.Ordinal).SetEquals(files.Keys))
    {
        problems.Add($"{named}: files=\"{string.Join(' ', order)}\", and the folder holds {string.Join(' ', files.Keys.Order(StringComparer.Ordinal))}.");
        yield break;
    }

    var md = new StringBuilder($"# {element.Attribute("title")!.Value}\n\n");
    foreach (var name in order)
    {
        var text = File.ReadAllText(files[name]).ReplaceLineEndings("\n");
        var space = Regex.Match(text, @"^namespace Shop\.(.+);", RegexOptions.Multiline).Groups[1].Value.Replace('.', '/');
        var path = $"`{(space.StartsWith("Tests/", StringComparison.Ordinal) ? "Shop.Tests" + space[5..] : space)}/{name}.cs`:\n\n";
        foreach (var part in Regex.Split(text, @"^/\*\n(.*?)^\*/\n", RegexOptions.Multiline | RegexOptions.Singleline).Index().Where(static p => p.Item.Trim().Length > 0))
        {
            // The comments are the odd parts, the code around them the even ones.
            if (part.Index % 2 == 1)
            {
                md.Append(Regex.Replace(Regex.Replace(part.Item, @"\A\s*<page .*?/>", "", RegexOptions.Singleline), $@"\]\(({Regex.Escape(Site)}[^)]*)\)", m => $"]({Href(m.Groups[1].Value)})").Trim()).Append("\n\n");
            }
            else
            {
                md.Append(path).Append("```csharp\n").Append(part.Item.Trim('\n')).Append("\n```\n\n");
                path = "";
            }
        }
    }

    yield return new Entry(Path.GetFileName(folder), named + "/" + order[0] + ".cs", element, md.ToString().TrimEnd() + "\n");
}

// ---- A type's page ----

string OfType(PageOfCode page)
{
    var md = new StringBuilder($"# {page.Page.Attribute("title")!.Value}\n\n{Prose(page, page.Comment.Element("summary")!)}\n\n");
    CommandOf(page.Type, "##", md);
    foreach (var part in page.Comment.Elements().Where(static e => e.Name.LocalName is "example").Concat(page.Comment.Elements("remarks")))
    {
        Blocks(page, md, part);
    }

    Steps(page, md);
    MembersOf(page, md);
    SettingsOf(page, md);
    foreach (var command in page.Comment.Descendants("commands").Any() ? commands.Where(static c => c.Page is null) : [])
    {
        md.Append($"## `rask {command.Name}`\n\n{command.Summary}\n\n");
        CommandOf(command.Type, "###", md);
    }

    return md.ToString().TrimEnd() + "\n";
}

// What docs/ still holds of the subject: everything under its title.
string Rest(string address)
{
    var file = Path.Combine(root, "docs", address + ".md");
    if (!File.Exists(file))
    {
        return "";
    }

    var text = File.ReadAllText(file).ReplaceLineEndings("\n");
    return "\n" + text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..].Trim('\n') + "\n";
}

void Blocks(PageOfCode page, StringBuilder md, XElement parent) => Each(page, md, parent.Elements());

void Each(PageOfCode page, StringBuilder md, IEnumerable<XElement> blocks)
{
    foreach (var block in blocks)
    {
        switch (block.Name.LocalName)
        {
            // A paragraph of one bold phrase is a heading, and in italics one under it: an IDE shows it bold, the page as a heading.
            case "para" when block.Elements().ToList() is [{ Name.LocalName: "b" } title] && title.Value.Trim() == block.Value.Trim():
                md.Append(title.Element("i") is { } under ? $"### {Prose(page, under)}\n\n" : $"## {Prose(page, title)}\n\n");
                break;
            case "para":
                md.Append(Prose(page, block)).Append("\n\n");
                break;
            // A demo is a component of the site: compiled there, drawn live, its source shown beside it. An IDE shows what the element
            // says, so it says where the demo runs.
            case "code" when block.Attribute("source") is { } source:
                if (!block.Value.Contains(page.Url, StringComparison.Ordinal))
                {
                    problems.Add($"{page.File}: <code source=\"{source.Value}\"> says {page.Url} inside, for whoever reads it in an IDE.");
                }

                if (page.IsComponent)
                {
                    Example(page, md, block, source.Value);
                    break;
                }

                md.Append($"<!-- demo:{Kebab(Path.GetFileNameWithoutExtension(source.Value))} -->\n\n");
                break;
            case "code":
                md.Append($"```{block.Attribute("lang")?.Value ?? "csharp"}\n").Append(Code(block)).Append("\n```\n\n");
                break;
            // Every section of appsettings.json and the page that has it.
            case "sections":
                md.Append("| Section | |\n|---|---|\n");
                foreach (var section in settings.Where(static s => s.InFile is null))
                {
                    md.Append($"| [`{section.Section}`]({section.Page}.md{(pages.Any(p => p.Address == section.Page) ? "#settings" : "")}) | {InCell(section.About)} |\n");
                }

                md.Append('\n');
                break;
            // Every diagnostic, as its descriptor and the comment on it say it.
            case "diagnostics":
                Diagnostics(page, md);
                break;
            // Every command of the tool. One that has no page of its own follows at the end of this one.
            case "commands":
                md.Append("| Command | |\n|---|---|\n");
                foreach (var command in commands)
                {
                    var name = $"`rask {command.Name}`";
                    md.Append($"| {(command.Page is { } own ? $"[{name}]({own}.md)" : name)} | {InCell(command.Summary)} |\n");
                }

                md.Append('\n');
                break;
            case "list" when block.Attribute("type")?.Value is "table":
                Table(page, md, block);
                break;
            case "list":
                var mark = block.Attribute("type")?.Value is "number" ? "1." : "-";
                foreach (var item in block.Elements("item"))
                {
                    var term = item.Element("term") is { } t ? $"**{Prose(page, t)}** " : "";
                    md.Append($"{mark} {term}{Prose(page, item.Element("description") ?? item)}\n");
                }

                md.Append('\n');
                break;
            default:
                problems.Add($"{page.File}: <{block.Name}> has no form on a page.");
                break;
        }
    }
}

// An example of the kit's: the mark the site draws it at, with how high the box is and how wide what stands in it, and the code of its component.
void Example(PageOfCode page, StringBuilder md, XElement block, string source)
{
    var type = Path.GetFileNameWithoutExtension(source);
    if (!type.EndsWith("Example", StringComparison.Ordinal))
    {
        // A file to copy, as an app has it: under its name, without the lines that say where it stands here.
        if (texts.FirstOrDefault(s => s.File.StartsWith("src/Rask.Site.Kit/", StringComparison.Ordinal) && s.File.EndsWith("/" + source, StringComparison.Ordinal)).Text is { } file)
        {
            md.Append($"`{source}`:\n\n```csharp\n{Regex.Replace(file.ReplaceLineEndings("\n"), @"^namespace Rask\.Site\.Kit;\n\n", "", RegexOptions.Multiline).Trim()}\n```\n\n");
            return;
        }

        problems.Add($"{page.File}: <code source=\"{source}\"> names no file of src/Rask.Site.Kit.");
        return;
    }

    if (kit.Shown(type) is not { } code)
    {
        problems.Add($"{page.File}: <code source=\"{source}\"> names no example of src/Rask.Site.Kit.");
        return;
    }

    if (block.Attribute("live")?.Value is "false")
    {
        md.Append($"```csharp\n{code}\n```\n\n");
        return;
    }

    var kind = block.Attribute("window")?.Value is "true" ? "block" : "example"; // it fills a window of its own
    md.Append($"<!-- {kind}:{Kebab(type[..^"Example".Length], whole: true)}{(block.Attribute("room") is { } room ? " " + room.Value : "")} -->\n\n```csharp\n{code}\n```\n\n");
}

// ---- A component's page: what its parts say, under one set of headings, and each part with its steps ----

// The first comment has the headings and their order. What another half or another part says under one of them follows what is there.
string OfParts(PageOfCode page, string[] parts)
{
    const string OfThePart = "API Reference";
    var said = parts.ToDictionary(static p => p, p => kit.Sections("Ui" + p).ToList(), StringComparer.Ordinal);
    var own = page.Type.Identifier.Text[2..];
    var halves = kit.Sections(page.Type.Identifier.Text).ToList();
    var sections = halves[0];
    foreach (var more in halves.Skip(1).Concat(parts.Where(p => p != own).SelectMany(p => said[p])).SelectMany(static c => c).Where(static s => s.Heading.Length > 0))
    {
        if (sections.Find(s => s.Heading == more.Heading) is { } there)
        {
            there.Blocks.AddRange(more.Blocks);
        }
        else
        {
            sections.Add(more);
        }
    }

    var md = new StringBuilder($"# {page.Said("title")}\n\n{Prose(page, page.Comment.Element("summary")!)}\n\n");
    foreach (var section in sections.Where(static s => s.Heading != OfThePart && (s.Blocks.Count > 0 || s.Level == 2)))
    {
        md.Append(section.Heading.Length == 0 ? "" : $"{new string('#', section.Level)} {section.Heading}\n\n");
        Each(page, md, section.Blocks);
    }

    if (parts.Length == 0)
    {
        return md.ToString().TrimEnd() + "\n"; // a recipe or a guide
    }

    // What holds for every part, and the steps all of them take.
    var shared = page.Said("shares")!;
    var common = kit.Steps(shared[2..], []).Select(static s => s.Name).ToList();
    md.Append($"## {OfThePart}\n\n");
    Each(page, md, kit.Sections(shared).SelectMany(static c => c[0].Blocks));
    foreach (var part in parts)
    {
        md.Append($"### {part}\n\n");
        if (part == own)
        {
            Each(page, md, sections.Where(static s => s.Heading == OfThePart).SelectMany(static s => s.Blocks));
        }
        else
        {
            md.Append(kit.Summary("Ui" + part) is { } summary ? Prose(page, summary) + "\n\n" : "");
            Each(page, md, said[part].SelectMany(static c => c[0].Blocks));
        }

        var steps = kit.Steps(part, common);
        if (steps.Count > 0)
        {
            md.Append("| Step | Takes | |\n|---|---|---|\n");
            foreach (var step in steps)
            {
                md.Append($"| `.{step.Name}` | {InCell(step.Takes)} | {InCell(Prose(page, step.About))} |\n");
            }

            md.Append('\n');
        }
    }

    return md.ToString().TrimEnd() + "\n";
}

void Table(PageOfCode page, StringBuilder md, XElement list)
{
    var header = list.Element("listheader")!;
    md.Append($"| {Cell(header, "term")} | {Cell(header, "description")} |\n|---|---|\n");
    foreach (var item in list.Elements("item"))
    {
        md.Append($"| {Cell(item, "term")} | {Cell(item, "description")} |\n");
    }

    md.Append('\n');

    string Cell(XElement row, string name) => InCell(Prose(page, row.Element(name)!));
}

// The steps of a chain: the public properties a call site sets, of every part of the type; <page steps="none"> has no table.
void Steps(PageOfCode page, StringBuilder md)
{
    if (page.Page.Attribute("steps")?.Value is "none")
    {
        return;
    }

    var name = page.Type.Identifier.Text;
    var project = string.Join('/', page.File.Split('/')[..2]) + "/";
    var steps = texts
        .Where(s => s.File == page.File || (s.File.StartsWith(project, StringComparison.Ordinal) && s.Text.Contains($"partial class {name}", StringComparison.Ordinal)))
        .SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
            .Where(t => t.Identifier.Text == name && t.Arity == page.Type.Arity)
            .SelectMany(static t => t.Members.OfType<PropertyDeclarationSyntax>())
            .Where(static p => p.Modifiers.Any(SyntaxKind.PublicKeyword) && !p.Modifiers.Any(SyntaxKind.StaticKeyword)
                && p.AccessorList?.Accessors.Any(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration) && a.Modifiers.Count == 0) == true)
            .Select(p => (Name: p.Identifier.Text, Takes: p.Type.ToString(), Summary: Comment(p, s.File)?.Element("summary"))))
        .Where(static p => p.Summary is not null)
        .ToList();
    if (steps.Count == 0)
    {
        return;
    }

    md.Append("## Steps\n\n| Step | Takes | |\n|---|---|---|\n");
    foreach (var (step, takes, summary) in steps)
    {
        md.Append($"| `.{step}(…)` | `{InCell(takes)}` | {InCell(Prose(page, summary!))} |\n");
    }

    md.Append('\n');
}

// The settings a page is about, one table a section: what can be written in appsettings.json, its default, what it is for.
void SettingsOf(PageOfCode page, StringBuilder md)
{
    var own = settings.Where(s => s.Page == page.Address).ToList();
    if (own.Count == 0)
    {
        return;
    }

    if (own[0].InFile is { } file)
    {
        md.Append($"## Settings\n\nIn `{file}`; each may be left out.\n\n");
    }
    else
    {
        md.Append($"## Settings\n\nIn `appsettings.json`, or in the environment with `__` for each colon: `{own[0].Section.Replace(":", "__", StringComparison.Ordinal)}__{Values(own[0]).OrderBy(static v => Default(v).Length == 0).First().Identifier.Text}`.\n\n");
    }

    foreach (var section in own)
    {
        md.Append($"| `{section.Section}` | Default | |\n|---|---|---|\n");
        foreach (var value in Values(section))
        {
            if (Comment(value, section.File)?.Element("summary") is not { } summary)
            {
                problems.Add($"{section.File}: {value.Identifier.Text} is a setting and has no <summary>.");
                continue;
            }

            var name = section.InFile is null ? value.Identifier.Text : char.ToLowerInvariant(value.Identifier.Text[0]) + value.Identifier.Text[1..];
            md.Append($"| `{name}` | {Default(value)} | {InCell(WithoutDefault(Prose(page, summary)))} |\n");
        }

        md.Append('\n');
    }
}

// What configuration can say: neither code nor another section's own class.
IEnumerable<PropertyDeclarationSyntax> Values(Settings section) => section.Type.Members.OfType<PropertyDeclarationSyntax>()
    .Where(p => p.Modifiers.Any(SyntaxKind.PublicKeyword) && !p.Modifiers.Any(SyntaxKind.StaticKeyword) && p.ExpressionBody is null
        && p.AccessorList!.Accessors.All(static a => a.Modifiers.Count == 0)
        && !p.AttributeLists.ToString().Contains("JsonIgnore", StringComparison.Ordinal)
        && !Regex.IsMatch(p.Type.ToString(), "^(Func|Action)<")
        && settings.All(s => s.Type.Identifier.Text != p.Type.ToString().TrimEnd('?')));

// The IDE says the default in words; the table has it in the next column.
static string WithoutDefault(string summary) => string.Join(' ', Regex.Split(summary, @"(?<=\.) (?=[A-Z`*])")
    .Where(static (sentence, i) => i == 0 || !Regex.IsMatch(sentence, @"^\**(Defaults? |Unset by default|On by default|Off by default|[\w`. ]{1,24} by default\b)")));

// The initializer as appsettings.json would say it.
static string Default(PropertyDeclarationSyntax property)
{
    // A checked setter keeps the value, and its default, in a field.
    var kept = property.Parent!.ChildNodes().OfType<FieldDeclarationSyntax>().SelectMany(static f => f.Declaration.Variables)
        .FirstOrDefault(v => v.Identifier.Text == "_" + char.ToLowerInvariant(property.Identifier.Text[0]) + property.Identifier.Text[1..]);
    var text = (property.Initializer ?? kept?.Initializer)?.Value.ToString() ?? (property.Type.ToString() is "bool" ? "false" : "");
    text = property.Parent.ChildNodes().OfType<FieldDeclarationSyntax>().Where(static f => f.Modifiers.Any(SyntaxKind.ConstKeyword))
        .SelectMany(static f => f.Declaration.Variables).FirstOrDefault(v => v.Identifier.Text == text)?.Initializer?.Value.ToString() ?? text;
    text = Regex.Replace(text, @"^(\d+)L? \* 1024 \* 1024$", "$1 MB");
    text = Regex.Replace(text, @"^1024L? \* 1024$", "1 MB");
    text = Regex.Replace(text, @"^Timeout\.InfiniteTimeSpan$", "none");
    if (Regex.Match(text, @"^TimeSpan\.From(\w+)\(([\d.]+)\)$") is { Success: true } span)
    {
        var number = double.Parse(span.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        var time = span.Groups[1].Value switch
        {
            "Days" => TimeSpan.FromDays(number),
            "Hours" => TimeSpan.FromHours(number),
            "Minutes" => TimeSpan.FromMinutes(number),
            "Seconds" => TimeSpan.FromSeconds(number),
            _ => TimeSpan.FromMilliseconds(number),
        };
        text = time.ToString("c");
    }

    text = Regex.Replace(text, @"^(TimeSpan\.Zero)$", "00:00:00");
    text = Regex.Replace(text, @"^(?:[A-Z]\w+\.)+(\w+)$", "$1").Replace("_", "", StringComparison.Ordinal);
    return text is "" or "null" or "null!" or "\"\"" or "string.Empty" or "[]" ? "" : text.StartsWith("new", StringComparison.Ordinal) ? "" : $"`{InCell(text)}`";
}

// ---- The diagnostics ----

// A descriptor has the id, the title, what the compiler says and the explanation; the comment on its field has the code that is
// reported and the code that is right, and whatever the explanation leaves open.
void Diagnostics(PageOfCode page, StringBuilder md)
{
    var fixable = texts.Where(static s => s.File.StartsWith("src/Rask.Generators.CodeFixes/", StringComparison.Ordinal))
        .SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes()
            .Where(static n => n is PropertyDeclarationSyntax { Identifier.Text: "FixableDiagnosticIds" }
                || (n is FieldDeclarationSyntax f && f.Modifiers.Any(SyntaxKind.ConstKeyword)))
            .SelectMany(static n => Regex.Matches(n.ToString(), @"""(\w+\d+)""").Select(static m => m.Groups[1].Value))).ToHashSet(StringComparer.Ordinal);
    var all = texts.Where(static s => s.Text.Contains("DiagnosticDescriptor ", StringComparison.Ordinal))
        .SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Where(static f => f.Declaration.Type.ToString() is "DiagnosticDescriptor").Select(f => (s.File, Field: f)))
        .Select(d => (d.File, d.Field, Type: (TypeDeclarationSyntax)d.Field.Parent!, Given: Given(d.Field)))
        .Select(d => (d.File, d.Field, d.Type, Id: Text(d.Type, d.Given("id", 0)!), Title: Text(d.Type, d.Given("title", 1)!),
            Explained: Text(d.Type, d.Given("description", d.Field.Declaration.Variables[0].Initializer!.Value is BaseObjectCreationExpressionSyntax ? 6 : 3)!),
            Severity: Regex.Match(d.Field.ToString(), @"DiagnosticSeverity\.(\w+)") is { Success: true } m ? m.Groups[1].Value : d.Field.ToString().Contains("= Error(", StringComparison.Ordinal) ? "Error" : "Info"))
        .OrderBy(static d => d.Id, StringComparer.Ordinal).ToList();
    md.Append("| Id | | |\n|---|---|---|\n");
    foreach (var d in all)
    {
        md.Append($"| [{d.Id}](#{Section(d.Id)}) | {d.Severity} | {InCell(Plain(d.Title))} |\n");
    }

    md.Append('\n');
    foreach (var d in all)
    {
        md.Append($"## {d.Id}\n\n**{Plain(d.Title)}** · {d.Severity}\n\n{Plain(d.Explained)}\n\n");
        var comment = Comment(d.Field, d.File);
        // The title again, for the comment to have one, is not said twice.
        if (comment?.Element("summary") is { } more && !more.Value.StartsWith(d.Id, StringComparison.Ordinal))
        {
            md.Append(Prose(page, more)).Append("\n\n");
        }

        if (comment?.Element("example")?.Elements("code").ToList() is not [var reported, var right])
        {
            problems.Add($"{d.File}: the comment on {d.Id}'s descriptor has an <example> of two <code>s, what is reported and what is right.");
            continue;
        }

        md.Append($"Reported:\n\n{Fenced(reported)}Right:\n\n{Fenced(right)}");
        if (fixable.Contains(d.Id))
        {
            md.Append("Your editor offers to write it (Ctrl+. or Alt+Enter).\n\n");
        }
    }

    static string Fenced(XElement code) => $"```{code.Attribute("lang")?.Value ?? "csharp"}\n{Code(code)}\n```\n\n";

    // An argument by its name, or by its place when it has none.
    static Func<string, int, ExpressionSyntax?> Given(FieldDeclarationSyntax field)
    {
        var arguments = field.Declaration.Variables[0].Initializer!.Value.ChildNodes().OfType<ArgumentListSyntax>().Single().Arguments;
        return (name, place) => (arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == name)
            ?? (place < arguments.Count && arguments[place].NameColon is null ? arguments[place] : null))?.Expression;
    }

    // What the compiler says is no Markdown: a type's <T> and a * stand for themselves.
    static string Plain(string text) => text.Replace("<", "&lt;", StringComparison.Ordinal).Replace("*", "\\*", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

// ---- A command of the tool, as its own --help says it ----

void CommandOf(TypeDeclarationSyntax type, string heading, StringBuilder md)
{
    if (commands.All(c => c.Type.Identifier.Text != type.Identifier.Text))
    {
        return;
    }

    md.Append($"```bash\n{string.Join('\n', Said(type, "Examples"))}\n```\n\n`{Said(type, "Usage")[0]}`\n\n");
    var arguments = Said(type, "Arguments");
    if (arguments.Count > 0)
    {
        Rows(arguments.Chunk(2).Select(static a => (a[0], a[1])), "Argument");
    }

    var declared = type.Members.OfType<MethodDeclarationSyntax>().SingleOrDefault(static m => m.Identifier.Text is "CreateSchema")
        ?.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(static i => (Call: i, Name: (i.Expression as MemberAccessExpressionSyntax)?.Name.Identifier))
        .Where(static c => c.Name is not null).OrderBy(static c => c.Name!.Value.SpanStart)
        .Select(static c => (Method: c.Name!.Value.Text, Given: c.Call.ArgumentList.Arguments)).ToList() ?? [];
    var verbs = declared.Where(static d => d.Method is "Verb").Select(d => d.Given.Select(a => Text(type, a.Expression)).ToList()).ToList();
    if (verbs.Count > 0)
    {
        Rows(verbs.Select(static v => (string.Join("`, `", v.Where(static (_, i) => i != 1)), v[1])), "Action");
    }

    var switches = declared.Where(static d => d.Method is "Option" or "MultiOption" or "Flag" or "WithJson").Select(d => d.Method is "WithJson"
        ? (Name: "--json", Description: "Print the result as JSON instead of a human-readable report.", Group: "")
        : Switch(d.Method, d.Given)).ToList();
    foreach (var group in switches.GroupBy(static o => o.Group))
    {
        if (group.Key.Length > 0)
        {
            md.Append($"{heading} {group.Key}\n\n");
        }

        Rows(group.Select(static o => (o.Name, o.Description)), "Option");
    }

    void Rows(IEnumerable<(string Name, string Description)> rows, string head)
    {
        md.Append($"| {head} | |\n|---|---|\n");
        foreach (var (name, description) in rows)
        {
            md.Append($"| `{InCell(name)}` | {InCell(description.Replace("<", "&lt;", StringComparison.Ordinal).Replace("*", "\\*", StringComparison.Ordinal))} |\n");
        }

        md.Append('\n');
    }

    (string Name, string Description, string Group) Switch(string method, SeparatedSyntaxList<ArgumentSyntax> given)
    {
        string? Of(string name, int place) =>
            (given.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == name) ?? given.Take(place + 1).Skip(place).FirstOrDefault(static a => a.NameColon is null))
            is { Expression: var e } && !e.IsKind(SyntaxKind.NullLiteralExpression) ? Text(type, e) : null;
        var value = method is "Flag" ? 0 : 1;
        return ((Of("shortName", 1) is { } letter ? $"-{letter}, " : "") + $"--{Of("longName", 0)}" + (value == 1 && Of("valueHint", 2) is { } hint ? $" <{hint}>" : ""),
            Of("description", 2 + value) ?? "", Of("group", 3 + value) ?? "");
    }
}

// What a command answers with one of its properties: every text in it, in order.
List<string> Said(TypeDeclarationSyntax type, string property) => type.Members.OfType<PropertyDeclarationSyntax>()
    .Where(p => p.Identifier.Text == property).SelectMany(static p => p.DescendantNodes().OfType<LiteralExpressionSyntax>())
    .Where(static l => l.IsKind(SyntaxKind.StringLiteralExpression)).Select(static l => l.Token.ValueText).ToList();

string Text(TypeDeclarationSyntax type, ExpressionSyntax said)
{
    switch (said)
    {
        case LiteralExpressionSyntax literal:
            return literal.Token.ValueText;
        case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum:
            return Text(type, sum.Left) + Text(type, sum.Right);
        case ParenthesizedExpressionSyntax { Expression: var inside }:
            return Text(type, inside);
        case InterpolatedStringExpressionSyntax sentence:
            return string.Concat(sentence.Contents.Select(part => part is InterpolationSyntax hole ? Text(type, hole.Expression) : ((InterpolatedStringTextSyntax)part).TextToken.ValueText));
        case IdentifierNameSyntax name when type.Members.OfType<FieldDeclarationSyntax>().SelectMany(static f => f.Declaration.Variables)
            .FirstOrDefault(v => v.Identifier.Text == name.Identifier.Text)?.Initializer is { Value: var value }:
            return Text(type, value);
        default:
            problems.Add($"{type.Identifier.Text}: {said} is no text a page can take over; write it out where the option is declared.");
            return "";
    }
}

// <page members="Jobs Enqueuing">: what those types of the page's project offer, each public member with its summary; "Db.Lock" is
// one of a type's members alone, and an enum gives its names.
void MembersOf(PageOfCode page, StringBuilder md)
{
    var project = string.Join('/', page.File.Split('/')[..2]) + "/";
    foreach (var asked in (page.Page.Attribute("members")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
    {
        // The names of an enum, each with what its comment says.
        var names = texts.Where(s => s.File.StartsWith(project, StringComparison.Ordinal) && Regex.IsMatch(s.Text, $@"\benum {asked}\b"))
            .SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>()
                .Where(e => e.Identifier.Text == asked).SelectMany(static e => e.Members)
                .Select(m => (Call: m.Identifier.Text, Summary: Comment(m, s.File)?.Element("summary"))))
            .Where(static m => m.Summary is not null).ToList();
        if (names.Count > 0)
        {
            md.Append($"## `{asked}`\n\n| | |\n|---|---|\n");
            names.ForEach(row => md.Append($"| `{row.Call}` | {InCell(Prose(page, row.Summary!))} |\n"));
            md.Append('\n');
            continue;
        }

        var (name, only) = asked.Split('.') is [var type, var member] ? (type, member) : (asked, null);
        var rows = texts.Where(s => s.File.StartsWith(project, StringComparison.Ordinal) && Regex.IsMatch(s.Text, $@"\b(class|struct|record|interface) {name}\b"))
            .SelectMany(s => CSharpSyntaxTree.ParseText(s.Text, options).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
                .Where(t => t.Identifier.Text == name).SelectMany(static t => t.Members)
                .Where(static m => m is MethodDeclarationSyntax or PropertyDeclarationSyntax
                    && (m.Modifiers.Any(SyntaxKind.PublicKeyword) || m.Parent is InterfaceDeclarationSyntax)
                    && !m.Modifiers.Any(SyntaxKind.OverrideKeyword) && !m.AttributeLists.ToString().Contains("EditorBrowsable", StringComparison.Ordinal))
                // How a chain is awaited, which C# does.
                .Where(static m => m is not MethodDeclarationSyntax { Identifier.Text: "GetAwaiter" or "ConfigureAwait" or "AsTask" })
                .Where(m => only is null || Called("", m).StartsWith($".{only}(", StringComparison.Ordinal))
                .Select(m => (Call: Called(name, m), Summary: Comment(m, s.File)?.Element("summary"))))
            .Where(static m => m.Summary is not null).DistinctBy(static m => m.Call).ToList();
        if (rows.Count == 0)
        {
            problems.Add($"{page.File}: <page members=\"{asked}\"> has no public member with a summary in {project}.");
            continue;
        }

        md.Append($"## `{asked}`\n\n| | |\n|---|---|\n");
        rows.ForEach(row => md.Append($"| `{InCell(row.Call)}` | {InCell(Prose(page, row.Summary!))} |\n"));
        md.Append('\n');
    }
}

// As a call site writes it: a step of a chain begins with its dot, a static one with its type.
static string Called(string type, MemberDeclarationSyntax member)
{
    var before = member.Modifiers.Any(SyntaxKind.StaticKeyword) ? type : "";
    return member switch
    {
        MethodDeclarationSyntax { ParameterList.Parameters: var all } method when all is [var first, ..] && first.Modifiers.Any(SyntaxKind.ThisKeyword) =>
            $".{method.Identifier.Text}({Taken(all.Skip(1))})",
        MethodDeclarationSyntax method => $"{before}.{method.Identifier.Text}({Taken(method.ParameterList.Parameters)})",
        PropertyDeclarationSyntax property => $"{before}.{property.Identifier.Text}",
        _ => "",
    };

    static string Taken(IEnumerable<ParameterSyntax> parameters) => string.Join(", ", parameters
        .Where(static p => p.Type?.ToString() is not "CancellationToken").Select(static p => $"{p.Type} {p.Identifier.Text}"));
}

static string InCell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

string Prose(PageOfCode page, XElement element)
{
    var text = string.Concat(element.Nodes().Select(node => node switch
    {
        XText t => t.Value.Replace("<", "&lt;", StringComparison.Ordinal).Replace("*", "\\*", StringComparison.Ordinal),
        XElement { Name.LocalName: "c" } c => $"`{c.Value}`",
        XElement { Name.LocalName: "b" } b => $"**{Prose(page, b)}**",
        XElement { Name.LocalName: "i" } i => $"*{Prose(page, i)}*",
        XElement { Name.LocalName: "see" } see when see.Attribute("cref") is { } cref => Reference(page, cref.Value, see),
        XElement { Name.LocalName: "see" or "a" } link when link.Attribute("href") is { } href => $"[{Prose(page, link)}]({Href(href.Value)})",
        XElement { Name.LocalName: "see" or "paramref" or "typeparamref" } see => $"`{(see.Attribute("langword") ?? see.Attribute("name"))!.Value}`",
        XElement { Name.LocalName: "img" } img => Image(page, img),
        XElement other => Prose(page, other),
        _ => "",
    }));

    return Regex.Replace(text, @"\s+", " ").Trim();
}

// A type that is a page, or a member of one, is a link to it. Whether the name exists is the compiler's to say (CS1574).
string Reference(PageOfCode page, string cref, XElement see)
{
    var names = Regex.Replace(cref, @"\{[^}]*\}|\(.*\)|^\w:", "").Split('.');
    var text = see.Value.Trim() is { Length: > 0 } said ? said : null;
    // A name of the kit's is said, not linked: its parts have one page together.
    if (page.IsComponent || names.Reverse().Take(2).SelectMany(name => byType[name]).FirstOrDefault() is not { } target || target.Address == page.Address)
    {
        return text ?? $"`{names[^1]}`";
    }

    var member = byType.Contains(names[^1]) ? names[^1] : $"{names[^2]}.{names[^1]}";
    return $"[{text ?? $"`{member}`"}]({target.Address}.md)";
}

// A comment names another page by its whole address, which an IDE opens; the page links it like any other, by its file.
string Href(string href)
{
    if (string.Equals(href, $"{Origin}/docs/components/", StringComparison.Ordinal))
    {
        return href;
    }

    if (Regex.Match(href, $"^{Origin}/docs/components/(?<name>[a-z0-9-]+)/$") is { Success: true } component)
    {
        return component.Groups["name"].Value + ".md";
    }

    if (Regex.Match(href, $"^{Regex.Escape(Site)}(?<address>[a-z0-9-]+)/?(?<section>#.*)?$") is not { Success: true } page)
    {
        return href;
    }

    var file = Path.Combine(root, "docs", page.Groups["address"].Value + ".md");
    if (!File.Exists(file) && Directory.Exists(Path.Combine(root, "docs")) && Directory.EnumerateFiles(Path.Combine(root, "docs"), Path.GetFileName(file), SearchOption.AllDirectories).FirstOrDefault() is { } inFolder)
    {
        file = inFolder;
    }

    return Path.GetRelativePath(Path.Combine(root, "docs"), file).Replace('\\', '/') + page.Groups["section"].Value;
}

string Image(PageOfCode page, XElement img)
{
    var file = "src/Rask.Site/wwwroot/" + img.Attribute("src")!.Value;
    if (!File.Exists(Path.Combine(root, file)) || img.Attribute("alt") is null)
    {
        problems.Add($"{page.File}: <img src=\"{img.Attribute("src")!.Value}\"> names a file under src/Rask.Site/wwwroot, and says it in alt.");
    }

    return $"![{img.Attribute("alt")?.Value}](../{file})";
}

static string Code(XElement code)
{
    var lines = code.Value.Split('\n').Select(static l => l.TrimEnd()).ToList();
    var margin = lines.Where(static l => l.Length > 0).Min(static l => l.Length - l.TrimStart().Length);
    return string.Join('\n', lines.Select(l => l.Length > margin ? l[margin..] : "")).Trim('\n');
}

static string Kebab(string name, bool whole = false) =>
    Regex.Replace(!whole && name.EndsWith("Demo", StringComparison.Ordinal) ? name[..^4] : name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

// ---- What a page may not say ----

// A link to a page or a section that is not there breaks the build; the links of docs/ are DocsLinkTests'.
void CheckLinks(Entry page)
{
    foreach (Match link in Regex.Matches(page.Text, @"\]\((?<folder>[a-z]+/)?(?<address>[a-z0-9-]+)\.md(#(?<section>[^)]+))?\)"))
    {
        var address = link.Groups["address"].Value;
        var file = Path.Combine(root, "docs", link.Groups["folder"].Value + address + ".md");
        var text = written.GetValueOrDefault(address) ?? (File.Exists(file) ? File.ReadAllText(file) : null);
        if (text is null)
        {
            problems.Add($"{page.File}: {Site}{address}/ is no page.");
        }
        else if (link.Groups["section"] is { Success: true, Value: var section }
                 && !Regex.Matches(text, @"^#{2,6} (.+)$", RegexOptions.Multiline).Any(h => Section(h.Groups[1].Value) == section))
        {
            problems.Add($"{page.File}: {Site}{address}/#{section} names no section of its page.");
        }
    }
}

// The site's own ids (Markdown.GitHubSlug), of a heading's text without its markup.
static string Section(string heading) => string.Concat(Regex.Replace(heading.Trim(), @"\[(.*?)\]\(.*?\)|[`*]", "$1")
    .Select(static c => char.IsWhiteSpace(c) ? "-" : char.IsLetterOrDigit(c) || c is '-' or '_' ? char.ToLowerInvariant(c).ToString() : ""));

// ---- The site's catalog ----

string Catalog()
{
    var code = new StringBuilder("""
        // Written by scripts/docs/pages.cs from the comments of src/.
        #nullable enable
        namespace Rask.Site.Features;

        internal static class CodePages
        {
            // Each at its place in its group's list.
            public static readonly (int Order, GuideEntry Guide)[] All =
            [

        """);
    var groups = (groupLines.FirstOrDefault()?.Said("groups") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    code.Replace("    // Each at its place in its group's list.\n", $"    /// <summary>The groups in the order the one page that names them says; a group it leaves out stands at the end, by the alphabet.</summary>\n    public static readonly string[] GroupOrder = [{string.Join(", ", groups.Select(Literal))}];\n\n    // Each at its place in its group's list.\n");
    foreach (var page in entries)
    {
        var sentences = Regex.Split(Opening(page.Text), @"(?<=[.!?]) (?=[A-Z<])");
        var description = page.Said("description") ?? sentences.Aggregate((all, next) => all.Length + 1 + next.Length <= 160 ? $"{all} {next}" : all);
        CheckResult(page.File, page.Said("search")!, description);
        code.Append($$"""
                    ({{int.Parse(page.Said("order")!)}}, new({{Literal(page.Address)}}, {{Literal(page.Said("title")!)}}, {{Literal(sentences[0])}}, {{Literal(page.Said("group")!)}})
                    {
                        SearchTitle = {{Literal(page.Said("search")!)}},
                        Description = {{Literal(description)}},
                        CodeFile = {{Literal(page.File)}},
                    }),

            """);
    }

    return code.Append("    ];\n}\n").ToString();
}

// The kit's pages for its menu, its search and the site's.
string KitCatalog()
{
    var code = new StringBuilder("""
        // Written by scripts/docs/pages.cs from the comments of src/Rask.Ui.
        #nullable enable
        namespace Rask.Site.Kit;

        public static partial class KitPages
        {

        """);
    foreach (var front in components.Where(static p => p.Name == PageOfCode.Front))
    {
        code.Append("    /// <summary>What the kit is, before its components.</summary>\n    public static KitPageEntry Introduction { get; } =\n").Append(Row(front, ";"));
    }

    code.Append("\n    /// <summary>Every page: what holds for all components, then each of them by its title, then what is drawn with one.</summary>\n    public static IReadOnlyList<KitPageEntry> All { get; } =\n    [\n");
    components.Where(static p => p.Name != PageOfCode.Front).OrderBy(static p => p.Said("group") switch { "Get Started" => 0, null => 1, _ => 2 }).ToList().ForEach(p => code.Append(Row(p, ",")));
    return code.Append("    ];\n}\n").ToString();

    string Row(PageOfCode page, string end)
    {
        var text = drawn[page.Name];
        var opening = Opening(text);
        CheckResult(page.File, page.Said("search")!, page.Said("description") ?? opening);
        // A heading said twice has a number after its id, as the page's own Markdown gives it.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var headings = Regex.Matches(Regex.Replace(text, "^```.*?^```", "", RegexOptions.Multiline | RegexOptions.Singleline), "^(###?) (.*)$", RegexOptions.Multiline)
            .Select(m => (Level: m.Groups[1].Length, Words: m.Groups[2].Value, Id: Section(m.Groups[2].Value))).ToList()
            .Select(h => $"new({h.Level}, {Literal(ids.TryAdd(h.Id, 0) ? h.Id : $"{h.Id}-{++ids[h.Id]}")}, {Literal(h.Words)})").ToList();
        // The examples in the order the page has them: what the app knows of the page's layout without its Markdown, which it does not carry.
        var examples = Regex.Matches(text, @"^<!-- (?<kind>example|block):(?<name>[\w-]+)(?: (?<room>[^>]*?))? -->$", RegexOptions.Multiline | RegexOptions.ExplicitCapture)
            .Select(m => $"new({Literal(m.Groups["name"].Value)}, {Literal(m.Groups["room"].Value)}, {(m.Groups["kind"].Value == "block" ? "true" : "false")})").ToList();
        // The stretches of text between the examples (the first is before the first, the last after the last) that have nothing in them, which the page does not draw.
        var body = text.Split("\n\n", 3) is [_, _, var rest] ? rest : "";
        var gaps = Regex.Split(body, @"^<!-- (?:example|block):[\w-]+(?: [^>]*?)? -->\n\n```\w*\n.*?\n```$", RegexOptions.Multiline | RegexOptions.Singleline).Select(static (g, i) => (g, i)).Where(static x => string.IsNullOrWhiteSpace(x.g)).Select(static x => x.i).ToList();
        return $"        new({Literal(page.Name)}, {Literal(page.Said("title")!)}, {Literal(opening)}, [{string.Join(", ", headings)}]) {{ {(page.Said("group") is { } group ? $"Group = {Literal(group)}, " : "")}{(examples.Count > 0 ? $"Examples = [{string.Join(", ", examples)}], " : "")}{(gaps.Count > 0 ? $"EmptyGaps = [{string.Join(", ", gaps)}], " : "")}SearchTitle = {Literal(page.Said("search")!)}, SearchDescription = {Literal(page.Said("description") ?? opening)} }}{end}\n";
    }
}

static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);

// What a page opens with, without its markup.
static string Opening(string page) => Regex.Replace(page.Split("\n\n")[1].Replace('\n', ' '), @"\[(.*?)\]\(.*?\)|[`*\\]", "$1").Replace("&lt;", "<", StringComparison.Ordinal);

void CheckResult(string file, string title, string description)
{
    if (description.Length is < 110 or > 160)
    {
        problems.Add($"{file}: a search result shows 110 to 160 characters, and the summary's first sentences are {description.Length}. Say it in <page description>.");
    }

    if (title.Length > 53)
    {
        problems.Add($"{file}: a search result shows 53 characters of a title, and <page search> is {title.Length}.");
    }
}

// ---- Reading and writing ----

// The comment as XML, its /// taken off; null when the node has none.
XElement? Comment(SyntaxNode node, string file)
{
    var lines = node.GetLeadingTrivia().ToFullString().Split('\n')
        .Select(static l => l.TrimStart()).Where(static l => l.StartsWith("///", StringComparison.Ordinal)).ToList();
    try
    {
        return lines.Count == 0 ? null : XElement.Parse("<doc>" + string.Join('\n', lines.Select(static l => l[3..])) + "</doc>", LoadOptions.PreserveWhitespace);
    }
    catch (XmlException e)
    {
        problems.Add($"{file}: the comment is no XML: {e.Message}");
        return null;
    }
}

// Only when it says something else, so a build with nothing new compiles nothing again; and whole, for a build that reads it meanwhile.
static void Save(string file, string text)
{
    if (!File.Exists(file) || File.ReadAllText(file) != text)
    {
        var whole = $"{file}.{Environment.ProcessId}";
        File.WriteAllText(whole, text);
        File.Move(whole, file, overwrite: true);
    }
}

// A type that is a page, or a method that is one and its type.
internal sealed record PageOfCode(string Address, string File, string Called, TypeDeclarationSyntax Type, XElement Comment, XElement Page)
{
    // The kit's own first page, whose address is that of its section.
    public const string Front = "introduction";

    // A page of the kit's has its whole address: /docs/components/button.
    public bool IsComponent => Address.StartsWith('/') && !IsIndex;

    // The Introduction: the page at the docs' own address.
    public bool IsIndex => Address == "/docs";

    public string Name => !IsComponent ? Called : Address == "/docs/components" ? Front : Address[(Address.LastIndexOf('/') + 1)..];

    public string Url => (IsComponent ? "https://rask.sh" + Address : "https://rask.sh/docs/" + Address) + "/";

    public string? Said(string name) => Page.Attribute(name)?.Value;
}

// The options class of one section of appsettings.json, or of the file it names, and the page its table stands on.
internal sealed record Settings(string Section, string Page, string About, string? InFile, string File, TypeDeclarationSyntax Type, XElement Comment);

// A command of the tool and the page about it, if it has one.
internal sealed record Command(string Name, string Summary, TypeDeclarationSyntax Type, string? Page);

// A page as the site gets it, a type's or a lesson's; its text without what docs/ still adds.
internal sealed record Entry(string Address, string File, XElement Page, string Text)
{
    public string? Said(string name) => Page.Attribute(name)?.Value;
}
