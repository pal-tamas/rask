using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK044 — a chain that writes the same property twice. The second call wins and the first is dead
///     code that renders nothing; the compiler is perfectly happy with it, which is the whole reason this
///     exists.
/// </summary>
public class DuplicateChainCallAnalyzerTests
{
    private const string Component = """
        namespace Demo
        {
            public sealed partial class Card : Rask.Core.Component
            {
                public string? Title { get; set; }
                public string? Note { get; set; }
                public string? ContainerClass { get; set; }
            }
        }
        """;

    [Fact]
    public async Task A_chain_that_sets_one_property_twice_is_reported()
    {
        var d = Assert.Single(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() => Card.Title("a").Note("n").Title("b");
                }
            }
            """));

        Assert.Equal("RASK044", d.Id);
        Assert.Contains("'Title'", d.GetMessage(), StringComparison.Ordinal);
    }

    // Once per chain, not once per link — and the name is the property, so the fix is obvious without
    // reading the chain back.
    [Fact]
    public async Task A_property_written_three_times_is_reported_once()
    {
        var d = Assert.Single(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() => Card.Title("a").Title("b").Title("c");
                }
            }
            """));

        Assert.Equal("RASK044", d.Id);
    }

    // The one step that adds: `.Validate(a).Validate(b)` runs a, then b if a let the value through.
    [Fact]
    public async Task A_chain_that_adds_a_second_rule_is_not_reported() =>
        Assert.Empty(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed class Draft { public string Name { get; set; } = ""; }

                public sealed partial class Page : Rask.Core.Component
                {
                    private readonly Draft _m = new();

                    protected override Rask.Core.Component? Render() =>
                        Input.Bind(() => _m.Name)
                            .Validate(v => v.Length < 3 ? new[] { "Too short." } : System.Array.Empty<string>())
                            .Validate(async v =>
                            {
                                await System.Threading.Tasks.Task.Yield();
                                return System.Array.Empty<string>();
                            });
                }
            }
            """));

    // A second `.Class(…)` adds to the first (owner decision 2026-10-21), and so does every class-carrying step:
    // naming one twice is the point, not a stale line.
    [Fact]
    public async Task A_chain_that_adds_a_second_class_is_not_reported() =>
        Assert.Empty(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() =>
                        Div[
                            Div.Class("w-full").Id("x").Class("mb-8", "p-4"),
                            Card.ContainerClass("max-h-80").Note("n").ContainerClass("rounded")];
                }
            }
            """));

    // A second `.Aria(…)` or `.Data(…)` adds its names.
    [Fact]
    public async Task A_chain_that_adds_other_names_is_not_reported() =>
        Assert.Empty(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() =>
                        Button.Aria("label", "Bold").Data("a", "1").Aria("pressed", "true").Data(("b", "2"), ("c", "3")).Data("d");
                }
            }
            """));

    [Fact]
    public async Task A_name_said_twice_is_reported()
    {
        var d = Assert.Single(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() => Button.Aria("label", "Bold").Id("x").Aria("label", "Italic");
                }
            }
            """));

        Assert.Contains("'Aria(\"label\")'", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_property_written_twice_beside_two_rules_is_still_reported()
    {
        var d = Assert.Single(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed class Draft { public string Name { get; set; } = ""; }

                public sealed partial class Page : Rask.Core.Component
                {
                    private readonly Draft _m = new();

                    protected override Rask.Core.Component? Render() =>
                        Input.Bind(() => _m.Name)
                            .Validate(v => System.Array.Empty<string>())
                            .Id("a")
                            .Validate(v => System.Array.Empty<string>())
                            .Id("b");
                }
            }
            """));

        Assert.Contains("'Id'", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chain_that_sets_each_property_once_is_not_reported() =>
        Assert.Empty(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() => Card.Title("a").Note("n");
                }
            }
            """));

    // Two chains in one expression are two chains: the same property named once in each is not a
    // duplicate, and reporting it would fire on every list of siblings that share a class.
    [Fact]
    public async Task The_same_property_on_two_separate_chains_is_not_reported() =>
        Assert.Empty(await AnalyzeAsync("""
            namespace Demo
            {
                public sealed partial class Page : Rask.Core.Component
                {
                    protected override Rask.Core.Component? Render() =>
                        Div[Card.Title("a"), Card.Title("b")];
                }
            }
            """));

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string page)
    {
        var run = BuilderGeneratorHarness.Run(Component + "\n" + page);
        var trees = run.Sources
            .Select(s => s.SourceText.ToString())
            .Prepend(Component + "\n" + page)
            .Select(s => CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.Latest)));

        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            trees,
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new DuplicateChainCallAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();

        return [.. all.Where(d => d.Id == "RASK044")];
    }
}
