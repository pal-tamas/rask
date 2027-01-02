// A component of many parts (Rask.Ui) as its own C# says it: the comments of a type's halves, its sections, and the steps its public members are.
// The generator of the comments (scripts/shadcn/generate.cs) asks it which steps there are; the pages are printed from it (pages.cs).
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A step of a part: `.Side(…)`, what it takes, what it is for.
internal sealed record PartStep(string Name, string Takes, XElement About);

// What stands under a heading of a comment, down to the next one. Level 2 is <para><b>…</b></para>, 3 is <para><b><i>…</i></b></para>, and what
// stands before the first has none.
internal sealed record Section(string Heading, int Level, List<XElement> Blocks);

internal sealed class PartsCode
{
    private readonly ILookup<string, TypeDeclarationSyntax> _types;
    private readonly ILookup<string, EnumDeclarationSyntax> _enums;
    private readonly List<string> _stops;

    public PartsCode(IEnumerable<string> sources, List<string> stops)
    {
        _stops = stops;
        var roots = sources.Select(static text => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse)).GetRoot()).ToList();
        _types = roots.SelectMany(static r => r.DescendantNodes().OfType<TypeDeclarationSyntax>()).ToLookup(static t => t.Identifier.Text, StringComparer.Ordinal);
        _enums = roots.SelectMany(static r => r.DescendantNodes().OfType<EnumDeclarationSyntax>()).ToLookup(static e => e.Identifier.Text, StringComparer.Ordinal);
    }

    public bool Has(string type) => _types.Contains(type);

    public XElement? Summary(string type) => Comments(type).Select(static c => c.Element("summary")).FirstOrDefault(static s => s is not null);

    /// <summary>What each half of a type says beside its summary, one list a half: a partial class may have a comment in each of its files.</summary>
    public IEnumerable<List<Section>> Sections(string type) => Comments(type).Select(Sections);

    /// <summary>What a component is written as: what its <c>Render</c> returns or does where that is all there is, or else the body of its class.</summary>
    public string? Shown(string type) => _types[type].FirstOrDefault() switch
    {
        null => null,
        { Members: [MethodDeclarationSyntax { ExpressionBody: { } render }] } => Dedented(render.Expression.ToFullString()),
        { Members: [MethodDeclarationSyntax { Body: { } render }] } => Dedented(string.Concat(render.Statements.Select(static s => s.ToFullString()))),
        var found => Dedented(string.Concat(found.Members.Select(static m => m.ToFullString()))),
    };

    // Without the margin all its lines have.
    public static string Dedented(string code)
    {
        var lines = code.ReplaceLineEndings("\n").Split('\n').Select(static l => l.TrimEnd()).ToList();
        var margin = lines.Where(static l => l.Length > 0).Select(static l => l.Length - l.TrimStart().Length).DefaultIfEmpty().Min();
        return string.Join('\n', lines.Select(l => l.Length > margin ? l[margin..] : "")).Trim('\n');
    }

    // The public members a call site sets, the bound half's among them, a part's own first; what every part takes (`shared`) is said once on a page.
    public IReadOnlyList<PartStep> Steps(string part, IReadOnlyCollection<string> shared)
    {
        var steps = new List<PartStep>();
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
                if (name.Length == 0 || shared.Contains(name) || steps.Exists(s => s.Name == name) || member.AttributeLists.ToString().Contains("EditorBrowsable", StringComparison.Ordinal))
                {
                    continue;
                }

                if (Said(member, name) is { } summary)
                {
                    steps.Add(new PartStep(name, takes, summary));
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

    private IEnumerable<XElement> Comments(string type) => _types[type].Select(Comment).OfType<XElement>();

    private static List<Section> Sections(XElement comment)
    {
        var sections = new List<Section> { new("", 2, []) };
        foreach (var block in comment.Elements("example").Concat(comment.Elements("remarks")))
        {
            if (!block.Elements().Any(static e => e.Name.LocalName is "para" or "code" or "list"))
            {
                sections[^1].Blocks.Add(new XElement("para", block.Nodes()));
                continue;
            }

            foreach (var each in block.Elements())
            {
                if (each.Name.LocalName is "para" && each.Elements().ToList() is [{ Name.LocalName: "b" } title] && title.Value.Trim() == each.Value.Trim())
                {
                    sections.Add(new Section(Regex.Replace(title.Value, @"\s+", " ").Trim(), title.Element("i") is null ? 2 : 3, []));
                }
                else
                {
                    sections[^1].Blocks.Add(each);
                }
            }
        }

        return sections;
    }

    private static XElement? Comment(SyntaxNode node)
    {
        var lines = node.GetLeadingTrivia().ToFullString().Split('\n').Select(static l => l.TrimStart()).Where(static l => l.StartsWith("///", StringComparison.Ordinal)).ToList();
        return lines.Count == 0 ? null : XElement.Parse("<doc>" + string.Join('\n', lines.Select(static l => l[3..])) + "</doc>", LoadOptions.PreserveWhitespace);
    }
}
