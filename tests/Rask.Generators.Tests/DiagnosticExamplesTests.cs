using System.Collections.Concurrent;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Tests;

/// <summary>
///     The comment on a diagnostic's descriptor shows the code that is reported and the code that is right, and the page of the
///     diagnostics shows them to a reader. Both are built as an app of their own: the first is reported under that id, the second
///     compiles and is not. An example with a <c>lang</c> is about a file or a project and is not built.
/// </summary>
public sealed class DiagnosticExamplesTests
{
    [Fact]
    public async Task What_a_diagnostic_shows_as_reported_is_reported_and_what_it_shows_as_right_is_not()
    {
        var root = RepoRoot();
        var usings = await File.ReadAllTextAsync(Path.Combine(root, "src/Rask.Templates/server/GlobalUsings.cs"), TestContext.Current.CancellationToken);
        var examples = RepoFiles.EnumerateSourceFiles(Path.Combine(root, "src")).Where(static f => f.EndsWith(".cs", StringComparison.Ordinal))
            .Select(File.ReadAllText).Where(static text => text.Contains("DiagnosticDescriptor ", StringComparison.Ordinal))
            .SelectMany(Examples).ToList();

        var wrong = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(examples, TestContext.Current.CancellationToken, async (example, _) =>
        {
            foreach (var problem in await Problems(example, usings))
            {
                wrong.Add(problem);
            }
        });

        Assert.True(wrong.IsEmpty, "The examples of these diagnostics say what is not so:\n" + string.Join('\n', wrong.Order(StringComparer.Ordinal)));
        Assert.True(examples.Count > 100, $"{examples.Count} descriptors with two examples were found.");
    }

    private static async Task<List<string>> Problems((string Id, string Reported, string Right) example, string usings)
    {
        var reported = await Reports(example.Reported);
        var right = await Reports(example.Right);
        var problems = right.Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == example.Id)
            .Select(d => $"{example.Id}, right: {d.Id} {d.GetMessage()} | {Line(d)}").Distinct(StringComparer.Ordinal).Take(4).ToList();
        if (reported.All(d => d.Id != example.Id))
        {
            problems.Add($"{example.Id}, reported: is not; the build says {string.Join("; ", reported.Where(static d => d.Severity > DiagnosticSeverity.Info).Take(4).Select(static d => $"{d.Id} {d.GetMessage()} | {Line(d)}"))}");
        }

        return problems;

        Task<List<Diagnostic>> Reports(string code) => AppCompilation.Reports(
            [("Example.cs", ExamplesInCommentsTests.InAnApp(code)), ("GlobalUsings.cs", usings)], AppCompilation.ServerUsings, OutputKind.DynamicallyLinkedLibrary);
    }

    private static string? Line(Diagnostic said) =>
        said.Location.SourceTree?.GetText().Lines[said.Location.GetLineSpan().StartLinePosition.Line].ToString().Trim();

    private static IEnumerable<(string Id, string Reported, string Right)> Examples(string source) =>
        from field in CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)).GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>()
        where field.Declaration.Type.ToString() == "DiagnosticDescriptor"
        let lines = field.GetLeadingTrivia().ToFullString().Split('\n').Select(static l => l.Trim()).Where(static l => l.StartsWith("///", StringComparison.Ordinal))
        let codes = XElement.Parse($"<doc>{string.Join('\n', lines.Select(static l => l[3..]))}</doc>", LoadOptions.PreserveWhitespace)
            .Element("example")?.Elements("code").ToList()
        where codes is { Count: 2 } && codes.All(static c => !c.HasAttributes)
        select (Id(field), codes[0].Value, codes[1].Value);

    // The first argument, or what the constant it names says.
    private static string Id(FieldDeclarationSyntax field)
    {
        var said = field.DescendantNodes().OfType<ArgumentSyntax>().First().Expression;
        var id = said is IdentifierNameSyntax name
            ? field.Parent!.ChildNodes().OfType<FieldDeclarationSyntax>().SelectMany(static f => f.Declaration.Variables)
                .First(v => v.Identifier.Text == name.Identifier.Text).Initializer!.Value
            : said;
        return ((LiteralExpressionSyntax)id).Token.ValueText;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Rask.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
