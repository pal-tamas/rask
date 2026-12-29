#:package Microsoft.CodeAnalysis.CSharp
// Writes the documentation's pages from the /// comments of src/: one page for every type whose comment has a <page>.
//   dotnet run scripts/docs/pages.cs <out dir>
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = Directory.GetCurrentDirectory();
var output = Directory.CreateDirectory(args is [var dir, ..] ? dir : "artifacts/docs").FullName;
var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse, preprocessorSymbols: ["NET11_0"]);
var written = 0;

foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
{
    var text = File.ReadAllText(file);
    if (!text.Contains("/// <page ", StringComparison.Ordinal))
    {
        continue;
    }

    foreach (var type in CSharpSyntaxTree.ParseText(text, options).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
    {
        if (Comment(type) is { } comment && comment.Element("page") is { } page)
        {
            var address = page.Attribute("address")!.Value;
            File.WriteAllText(Path.Combine(output, address + ".md"), Page(type, comment, page));
            Console.WriteLine($"{address}.md from {Path.GetRelativePath(root, file)}");
            written++;
        }
    }
}

return written > 0 ? 0 : 1;

static string Page(TypeDeclarationSyntax type, XElement comment, XElement page)
{
    var md = new StringBuilder($"# {page.Attribute("title")!.Value}\n\n{Prose(comment.Element("summary")!)}\n\n");

    foreach (var example in comment.Elements("example"))
    {
        Blocks(md, example);
    }

    if (comment.Element("remarks") is { } remarks)
    {
        Blocks(md, remarks);
    }

    var steps = type.Members.OfType<PropertyDeclarationSyntax>()
        .Where(static p => p.Modifiers.Any(SyntaxKind.PublicKeyword) && p.AccessorList?.Accessors.Any(SyntaxKind.SetAccessorDeclaration) == true)
        .Select(static p => (p.Identifier.Text, Type: p.Type.ToString(), Summary: Comment(p)?.Element("summary")))
        .Where(static p => p.Summary is not null)
        .ToList();
    if (steps.Count > 0)
    {
        md.Append("## Steps\n\n| Step | Takes | |\n|---|---|---|\n");
        foreach (var (name, takes, summary) in steps)
        {
            md.Append($"| `.{name}(…)` | `{takes.Replace("|", "\\|")}` | {Prose(summary!).Replace("|", "\\|")} |\n");
        }
    }

    return md.ToString().TrimEnd() + "\n";
}

static void Blocks(StringBuilder md, XElement parent)
{
    foreach (var block in parent.Elements())
    {
        switch (block.Name.LocalName)
        {
            // A paragraph of one bold phrase is a heading: an IDE shows it bold, the page as a heading.
            case "para" when block.Elements().ToList() is [{ Name.LocalName: "b" } title] && title.Value.Trim() == block.Value.Trim():
                md.Append($"## {title.Value.Trim()}\n\n");
                break;
            case "para":
                md.Append(Prose(block)).Append("\n\n");
                break;
            // A demo is a component of the site: compiled there, drawn live, its source shown beside it.
            case "code" when block.Attribute("source") is { } source:
                md.Append($"<!-- demo:{Kebab(Path.GetFileNameWithoutExtension(source.Value))} -->\n\n");
                break;
            case "code":
                md.Append("```csharp\n").Append(Code(block)).Append("\n```\n\n");
                break;
            case "list":
                Table(md, block);
                break;
            default:
                throw new InvalidOperationException($"<{block.Name}> has no form on a page.");
        }
    }
}

static void Table(StringBuilder md, XElement list)
{
    var header = list.Element("listheader")!;
    md.Append($"| {Cell(header, "term")} | {Cell(header, "description")} |\n|---|---|\n");
    foreach (var item in list.Elements("item"))
    {
        md.Append($"| {Cell(item, "term")} | {Cell(item, "description")} |\n");
    }

    md.Append('\n');

    static string Cell(XElement row, string name) => Prose(row.Element(name)!).Replace("|", "\\|");
}

static string Prose(XElement element)
{
    var text = string.Concat(element.Nodes().Select(static node => node switch
    {
        XText t => t.Value,
        XElement { Name.LocalName: "c" } c => $"`{c.Value}`",
        XElement { Name.LocalName: "b" } b => $"**{b.Value}**",
        XElement { Name.LocalName: "see" or "paramref" or "typeparamref" } see => $"`{Name(see)}`",
        XElement { Name.LocalName: "a" } a => $"[{a.Value}]({a.Attribute("href")!.Value})",
        XElement other => Prose(other),
        _ => "",
    }));

    return Regex.Replace(text, @"\s+", " ").Trim();

    static string Name(XElement see) =>
        (see.Attribute("cref") ?? see.Attribute("langword") ?? see.Attribute("name"))!.Value.Split('.')[^1];
}

static string Code(XElement code)
{
    var lines = code.Value.Split('\n').Select(static l => l.TrimEnd()).ToList();
    var margin = lines.Where(static l => l.Length > 0).Min(static l => l.Length - l.TrimStart().Length);
    return string.Join('\n', lines.Select(l => l.Length > margin ? l[margin..] : "")).Trim('\n');
}

static string Kebab(string name) =>
    Regex.Replace(name.EndsWith("Demo", StringComparison.Ordinal) ? name[..^4] : name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

// The comment as XML, its /// taken off; null when the node has none. One that is no XML throws, naming the line.
static XElement? Comment(SyntaxNode node)
{
    var lines = node.GetLeadingTrivia().ToFullString().Split('\n')
        .Select(static l => l.TrimStart()).Where(static l => l.StartsWith("///", StringComparison.Ordinal)).ToList();
    return lines.Count == 0 ? null : XElement.Parse("<doc>" + string.Join('\n', lines.Select(static l => l[3..])) + "</doc>", LoadOptions.PreserveWhitespace);
}
