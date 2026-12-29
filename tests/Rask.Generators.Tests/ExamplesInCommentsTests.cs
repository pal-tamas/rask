using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Tests;

/// <summary>
///     Every <c>&lt;example&gt;</c> written in a comment of <c>src/</c> on a type that is a page compiles as it stands, with the usings a
///     Rask app has. One that names a <c>source</c> is a component of the site, which the site's own build compiles.
/// </summary>
public sealed class ExamplesInCommentsTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Rask;
        using Rask.Core;
        using Rask.Core.Forms;
        using Rask.Core.Routing;

        namespace Demo;


        """;

    public static TheoryData<string, string> Examples()
    {
        var examples = new TheoryData<string, string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (!text.Contains("/// <page ", StringComparison.Ordinal))
            {
                continue;
            }

            var number = 0;
            foreach (Match match in Regex.Matches(text, @"^[ \t]*///[ \t]*<code>[ \t]*\r?\n(?<lines>(?:[ \t]*///.*\r?\n)*?)[ \t]*///[ \t]*</code>", RegexOptions.Multiline))
            {
                var lines = match.Groups["lines"].Value.Split('\n').Select(static l => l.TrimStart()).Select(static l => l.StartsWith("///", StringComparison.Ordinal) ? l[3..] : l);
                examples.Add($"{Path.GetFileName(file)} {++number}", XElement.Parse($"<code>{string.Join('\n', lines)}</code>", LoadOptions.PreserveWhitespace).Value);
            }
        }

        return examples;
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void An_example_written_in_a_comment_compiles(string where, string code)
    {
        var errors = BuilderGeneratorHarness.Compile(Usings + code)
            .GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.True(errors.Length == 0, $"{where} does not compile:\n" + string.Join("\n", errors.Select(static d => $"  {d.Id} {d.GetMessage()}")));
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
