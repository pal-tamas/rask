using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Tests;

/// <summary>
///     The C# examples in the comment of a type that is a page compile as an app: one app a page, so an example may use what
///     the one before it declared. Statements stand in a method of their own, markup alone and the members of a component in a component. An example that names a <c>source</c> is a component
///     of the site, which the site's own build compiles; one with a <c>lang</c> is not C#.
/// </summary>
public sealed class ExamplesInCommentsTests
{
    public static TheoryData<string> Pages() =>
        new(RepoFiles.EnumerateSourceFiles(Path.Combine(RepoRoot(), "src"))
            .Where(static file => file.EndsWith(".cs", StringComparison.Ordinal) && File.ReadAllText(file) is var text && (text.Contains("/// <page ", StringComparison.Ordinal) || (IsKit(file) && text.Contains("<code><![CDATA[", StringComparison.Ordinal))))
            .Select(static file => Path.GetRelativePath(RepoRoot(), file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_examples_of_a_page_compile_as_an_app(string file)
    {
        // What `rask new` gives every file of an app; one that draws with Rask.Ui has it in place of the older kit.
        var isKit = IsKit(file);
        var given = File.ReadAllText(Path.Combine(RepoRoot(), "src/Rask.Templates/server/GlobalUsings.cs"));
        var usings = (Path: "GlobalUsings.cs", Text: isKit ? given.Replace("global using Rask.Old;", "", StringComparison.Ordinal) : given);
        var examples = Examples(File.ReadAllText(Path.Combine(RepoRoot(), file)), isKit)
            .Select(static (code, index) => (Path: $"Example{index + 1}.cs", Text: InAComponent(code, index + 1) ?? InAnApp(code)))
            .Append(usings)
            .Concat(file.StartsWith("src/Rask.Site.Kit/Examples/", StringComparison.Ordinal) ? Recipes() : []);

        var errors = AppCompilation.Errors(examples, AppCompilation.ServerUsings, OutputKind.DynamicallyLinkedLibrary,
            isKit ? [GeneratorDriverFixture.AssemblyReference("Rask.Ui")] : []);

        Assert.True(errors.Count == 0, $"{file} has examples that do not compile:\n" + string.Join('\n', errors.Select(Say)));
    }

    private static bool IsKit(string file) => file.Contains("src/Rask.Ui/", StringComparison.Ordinal) || file.Contains("src/Rask.Site.Kit/Examples/", StringComparison.Ordinal) || file.Contains("src/Rask.Site.Kit/Guides/", StringComparison.Ordinal) || file.Contains("src/Rask.Site.Kit/Generated/", StringComparison.Ordinal);

    // What a page shows as files to copy: the app has them.
    private static IEnumerable<(string Path, string Text)> Recipes() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src/Rask.Site.Kit/Recipes"), "*.cs", SearchOption.AllDirectories)
            .Select(static file => (Path.GetFileName(file), File.ReadAllText(file).Replace("namespace Rask.Site.Kit;", "namespace Shop;", StringComparison.Ordinal)));

    private static string Say(Diagnostic error)
    {
        var place = error.Location.GetLineSpan();
        var line = error.Location.SourceTree?.GetText().Lines[place.StartLinePosition.Line].ToString().Trim();
        return $"  {place.Path}: {error.Id} {error.GetMessage()}\n      {line}";
    }

    // A part of the kit says what only Rask has to in its half by hand, which has no <page> of its own.
    private static IEnumerable<string> Examples(string source, bool isKit) =>
        CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)).GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>()
            .Select(static member => member.GetLeadingTrivia().ToFullString()).Where(comment => comment.Contains(isKit ? "<code><![CDATA[" : "<page ", StringComparison.Ordinal))
            .Select(static comment => comment.Split('\n')
                .Select(static line => line.Trim())
                .Where(static line => line.StartsWith("///", StringComparison.Ordinal))
                .Select(static line => line[3..]))
            .Select(static lines => XElement.Parse($"<doc>{string.Join('\n', lines)}</doc>", LoadOptions.PreserveWhitespace))
            .Where(comment => isKit || comment.Element("page") is not null)
            .SelectMany(static comment => comment.Descendants("code"))
            .Where(static code => !code.HasAttributes)
            .Select(static code => code.Value);

    internal static string InAnApp(string example)
    {
        var unit = CSharpSyntaxTree.ParseText(example, new CSharpParseOptions(LanguageVersion.Latest)).GetCompilationUnitRoot();
        var statements = string.Concat(unit.Members.OfType<GlobalStatementSyntax>().Select(static s => s.ToFullString()));
        var types = string.Concat(unit.Members.Where(static m => m is not GlobalStatementSyntax).Select(static m => m.ToFullString()));

        return $$"""
            {{unit.Usings.ToFullString()}}
            namespace Shop
            {
            {{types}}
            file static class Example
            {
                public static async Task Run()
                {
                    await Task.CompletedTask;
            {{statements}}
                }
            }
            }
            """;
    }

    // `Ui.Button["Save"]` is what a Render returns, `return Ui.Select[…];` how one ends, and a Render with what it draws from the body of its class.
    private static string? InAComponent(string example, int number)
    {
        var markup = SyntaxFactory.ParseExpression(example.Trim());
        var members = !markup.ContainsDiagnostics && markup.FullSpan.Length == example.Trim().Length ? $"protected override Component? Render() =>\n{example.Trim()};"
            : Regex.IsMatch(example, @"^\s*return [A-Z]", RegexOptions.Multiline) && !example.Contains("Render()", StringComparison.Ordinal) && !example.Contains("class ", StringComparison.Ordinal) ? $"protected override Component? Render()\n{{\n{example}\n}}"
            : Regex.IsMatch(example, @"^\s*protected override Component\? Render\(\)", RegexOptions.Multiline) && !example.Contains("class ", StringComparison.Ordinal) ? example
            : null;

        return members is null ? null : $"namespace Shop;\n\npublic sealed partial class Example{number} : Component\n{{\n{members}\n}}\n";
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
