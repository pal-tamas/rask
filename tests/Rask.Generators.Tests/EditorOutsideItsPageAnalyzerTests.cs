using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>RASK266: an aggregate's editor, <c>X.Editor(…)</c>, called outside a <c>[Route]</c> page's own code.</summary>
public class EditorOutsideItsPageAnalyzerTests
{
    // The real Rask.UiAggregateEditor, returned as the generated Editor(…) returns it.
    private const string Crew = """
                                using Rask.Core;
                                using Rask.Core.Routing;

                                public sealed class Crew
                                {
                                    public static Rask.UiAggregateEditor<Crew, int, object>? Editor() => null;
                                }

                                """;

    [Fact]
    public async Task An_editor_called_in_a_component_that_is_no_page_is_reported()
    {
        var diagnostics = await GetDiagnosticsAsync(Crew + """
                                                           public sealed class CrewForm : Component
                                                           {
                                                               protected override Component? Render() => Crew.Editor();
                                                           }
                                                           """);

        var d = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("'Crew.Editor(…)'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'CrewForm'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("/{id}/edit", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_editor_called_in_a_route_pages_own_members_is_left_alone()
    {
        var diagnostics = await GetDiagnosticsAsync(Crew + """
                                                           [Route("/crew")]
                                                           public sealed partial class CrewPage : Component
                                                           {
                                                               protected override Component? Render() => Editor();

                                                               private static Component? Editor() => Crew.Editor();
                                                           }
                                                           """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_method_of_another_name_or_return_is_left_alone()
    {
        var diagnostics = await GetDiagnosticsAsync("""
                                                    using Rask.Core;

                                                    public static class Tools { public static Component? Editor() => null; }

                                                    public sealed class Notes : Component
                                                    {
                                                        protected override Component? Render() => Tools.Editor();
                                                    }
                                                    """);

        Assert.Empty(diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [syntaxTree],
            GeneratorDriverFixture.BuildReferences().Append(GeneratorDriverFixture.AssemblyReference("Rask.Ui")),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        Assert.False(
            compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),
            "the test source must compile: " + string.Join("; ", compilation.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())));

        var all = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new EditorOutsideItsPageAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        return all.Where(d => d.Id == "RASK266").ToImmutableArray();
    }
}
