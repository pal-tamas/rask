// The kit's C# as its documentation: what a type's /// comment says, and the steps its public members are.
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A step of a part: `.Side(…)`, what it takes, what it is for.
internal sealed record KitStep(string Name, string Takes, string About);

internal sealed class KitCode
{
    // What every part takes, said once on a page by the comment on UiPart.
    private static readonly string[] Common = ["Id", "Class", "Style", "Data", "Aria"];

    private readonly ILookup<string, TypeDeclarationSyntax> _types;
    private readonly ILookup<string, EnumDeclarationSyntax> _enums;
    private readonly List<string> _stops;

    public KitCode(IEnumerable<string> sources, List<string> stops)
    {
        _stops = stops;
        var roots = sources.Select(static text => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse)).GetRoot()).ToList();
        _types = roots.SelectMany(static r => r.DescendantNodes().OfType<TypeDeclarationSyntax>()).ToLookup(static t => t.Identifier.Text, StringComparer.Ordinal);
        _enums = roots.SelectMany(static r => r.DescendantNodes().OfType<EnumDeclarationSyntax>()).ToLookup(static e => e.Identifier.Text, StringComparer.Ordinal);
    }

    public bool Has(string part) => _types.Contains("Ui" + part);

    public string Summary(string part) => Comments(part).Select(static c => c.Element("summary")).FirstOrDefault(static s => s is not null) is { } summary ? Prose(summary) : "";

    // The remarks and examples under their headings, a <para> of one bold phrase; "" is what stands under none.
    public IEnumerable<(string Heading, string Text)> Sections(string part)
    {
        var sections = new List<(string Heading, StringBuilder Text)> { ("", new StringBuilder()) };
        foreach (var block in Comments(part).SelectMany(static c => c.Elements().Where(static e => e.Name.LocalName is "remarks" or "example")))
        {
            if (!block.Elements().Any(static e => e.Name.LocalName is "para" or "code" or "list"))
            {
                sections[^1].Text.Append(Prose(block)).Append("\n\n");
                continue;
            }

            foreach (var each in block.Elements())
            {
                switch (each.Name.LocalName)
                {
                    case "para" when each.Elements().ToList() is [{ Name.LocalName: "b" } title] && title.Value.Trim() == each.Value.Trim():
                        sections.Add((Prose(title), new StringBuilder()));
                        break;
                    case "para":
                        sections[^1].Text.Append(Prose(each)).Append("\n\n");
                        break;
                    case "code":
                        sections[^1].Text.Append("```csharp\n").Append(Code(each)).Append("\n```\n\n");
                        break;
                    case "list":
                        sections[^1].Text.Append(string.Join('\n', each.Elements("item").Select(static i => "- " + Prose(i.Element("description") ?? i)))).Append("\n\n");
                        break;
                    default:
                        _stops.Add($"Ui{part}: <{each.Name}> has no form on a page.");
                        break;
                }
            }
        }

        return sections.Where(static s => s.Text.Length > 0).Select(static s => (s.Heading, s.Text.ToString().TrimEnd()));
    }

    // The public members a call site sets, the bound half's among them, a part's own first.
    public IReadOnlyList<KitStep> Steps(string part)
    {
        var steps = new List<KitStep>();
        foreach (var type in Line("Ui" + part).Concat(Line("UiBound" + part)))
        {
            foreach (var member in type.Members.Where(static m => m.Modifiers.Any(SyntaxKind.PublicKeyword) && !m.Modifiers.Any(SyntaxKind.StaticKeyword) && !m.Modifiers.Any(SyntaxKind.OverrideKeyword)))
            {
                var (name, takes) = member switch
                {
                    PropertyDeclarationSyntax { AccessorList: { } accessors } property when accessors.Accessors.Any(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration) && a.Modifiers.Count == 0) => (property.Identifier.Text, Takes(property.Type.ToString())),
                    MethodDeclarationSyntax method when method.ReturnType.ToString().StartsWith("Ui" + part, StringComparison.Ordinal) => (method.Identifier.Text, Code(string.Join(", ", method.ParameterList.Parameters.Select(static p => p.Type)))),
                    _ => ("", ""),
                };
                if (name.Length == 0 || Common.Contains(name) || steps.Exists(s => s.Name == name) || member.AttributeLists.ToString().Contains("EditorBrowsable", StringComparison.Ordinal))
                {
                    continue;
                }

                if (Said(member, name) is { } summary)
                {
                    steps.Add(new KitStep(name, takes, Prose(summary)));
                }
                else
                {
                    _stops.Add($"{type.Identifier.Text}.{name} has no <summary>, and is a step on the page of its component.");
                }
            }
        }

        return steps;
    }

    // A comment that says to take another's: <inheritdoc cref="UiBoundCalendar{T}.Min" />, or the member of that name of the bound half.
    private XElement? Said(MemberDeclarationSyntax member, string name)
    {
        var comment = Comment(member);
        if (comment?.Element("inheritdoc") is not { } from)
        {
            return comment?.Element("summary");
        }

        var (type, called) = from.Attribute("cref")?.Value is { } cref && Regex.Replace(cref, @"\{.*?\}|\(.*\)", "").Split('.') is [.., var t, var m] ? (t, m) : ("", name);
        return (type.Length > 0 ? Line(type) : _types.SelectMany(static g => g)).SelectMany(static t => t.Members).Where(o => o != member && Name(o) == called).Select(static o => Comment(o)?.Element("summary")).FirstOrDefault(static c => c is not null);

        static string Name(MemberDeclarationSyntax other) => other switch { PropertyDeclarationSyntax p => p.Identifier.Text, MethodDeclarationSyntax m => m.Identifier.Text, _ => "" };
    }

    // An enum's names are steps of their own: `.Outline`.
    private string Takes(string type)
    {
        var bare = type.TrimEnd('?');
        return _enums[bare.Split('.')[^1]].FirstOrDefault() is { } choices && bare.StartsWith("Ui.", StringComparison.Ordinal)
            ? string.Join(' ', choices.Members.Select(static m => $"`.{m.Identifier.Text}`"))
            : Code(bare);
    }

    private static string Code(string type) => type.Length == 0 ? "" : $"`{Regex.Replace(type, @"\b(?:Rask\.Core\.|System\.)+", "")}`";

    // The type and what it is made of, as far as the kit goes.
    private IEnumerable<TypeDeclarationSyntax> Line(string name)
    {
        for (var at = name; _types.Contains(at);)
        {
            foreach (var half in _types[at])
            {
                yield return half;
            }

            at = _types[at].Select(static t => t.BaseList?.Types.FirstOrDefault()?.Type.ToString()).FirstOrDefault(static b => b is not null) is { } based ? Regex.Replace(based, "<.*", "") : "";
        }
    }

    private IEnumerable<XElement> Comments(string part) => _types["Ui" + part].Select(Comment).OfType<XElement>();

    private static XElement? Comment(SyntaxNode node)
    {
        var lines = node.GetLeadingTrivia().ToFullString().Split('\n').Select(static l => l.TrimStart()).Where(static l => l.StartsWith("///", StringComparison.Ordinal)).ToList();
        return lines.Count == 0 ? null : XElement.Parse("<doc>" + string.Join('\n', lines.Select(static l => l[3..])) + "</doc>", LoadOptions.PreserveWhitespace);
    }

    private static string Prose(XElement element) => Regex.Replace(string.Concat(element.Nodes().Select(static node => node switch
    {
        XText t => t.Value.Replace("<", "&lt;", StringComparison.Ordinal).Replace("*", "\\*", StringComparison.Ordinal),
        XElement { Name.LocalName: "c" } c => $"`{c.Value}`",
        XElement { Name.LocalName: "b" } b => $"**{Prose(b)}**",
        XElement { Name.LocalName: "see" or "seealso" } see when see.Attribute("cref") is { } cref => $"`{Regex.Replace(cref.Value, @"\{.*\}|\(.*\)", "").Split('.')[^1]}`",
        XElement { Name.LocalName: "see" or "a" } link when link.Attribute("href") is { } href => $"[{Prose(link)}]({href.Value})",
        XElement { Name.LocalName: "see" or "paramref" or "typeparamref" } see => $"`{(see.Attribute("langword") ?? see.Attribute("name"))!.Value}`",
        XElement other => Prose(other),
        _ => "",
    })), @"\s+", " ").Trim();

    private static string Code(XElement code)
    {
        var lines = code.Value.Split('\n').Select(static l => l.TrimEnd()).ToList();
        var margin = lines.Where(static l => l.Length > 0).Min(static l => l.Length - l.TrimStart().Length);
        return string.Join('\n', lines.Select(l => l.Length > margin ? l[margin..] : "")).Trim('\n');
    }
}
