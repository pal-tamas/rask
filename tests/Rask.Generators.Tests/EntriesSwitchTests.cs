using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     <c>RaskEntries</c>: <c>All</c> (the default) gives every class every chain entry exactly as it always was; <c>Used</c>
///     gives a class the entries its own code names; anything else is RASK396.
/// </summary>
public class EntriesSwitchTests
{
    private const string Source = """
        using Rask.Core;
        namespace Demo;
        public partial class Page : Component { }
        public partial class Card : Component { public string? Note { get; set; } }
        public partial class Sidebar : Component { }
        """;

    [Fact]
    public void Without_the_property_every_class_is_given_every_entry_in_one_file()
    {
        var run = BuilderGeneratorHarness.Run(Source);

        var all = run.Source("RaskBuilderConsumerEntries.g.cs");

        Assert.Contains("private static global::Demo.Card Card =>", all, StringComparison.Ordinal);
        Assert.Contains("private static global::Demo.Sidebar Sidebar =>", all, StringComparison.Ordinal);
        Assert.DoesNotContain(run.Sources, static s => s.HintName.StartsWith("RaskBuilderConsumerEntries.Demo", StringComparison.Ordinal));
        Assert.Empty(run.WithId("RASK396"));
    }

    [Fact]
    public void All_written_out_is_the_same_text_as_no_property_at_all()
    {
        var without = BuilderGeneratorHarness.Run(Source).Source("RaskBuilderConsumerEntries.g.cs");

        var written = BuilderGeneratorHarness.Run(Source, null, entries: "All").Source("RaskBuilderConsumerEntries.g.cs");

        Assert.Equal(without, written);
    }

    [Fact]
    public void Used_writes_a_file_for_each_class_that_names_an_entry_and_no_file_of_all_of_them()
    {
        var run = BuilderGeneratorHarness.Run(Source.Replace("Page : Component { }", "Page : Component { private void Use() { _ = Card; } }", StringComparison.Ordinal), null, entries: "Used");

        var names = run.Sources.Select(static s => s.HintName).Where(static n => n.StartsWith("RaskBuilderConsumerEntries", StringComparison.Ordinal));

        Assert.Equal(["RaskBuilderConsumerEntries.Demo.Page.g.cs"], names);
        Assert.Empty(run.WithId("RASK396"));
    }

    [Fact]
    public void A_value_that_is_neither_is_RASK396_naming_the_two_and_every_class_is_given_every_entry()
    {
        var run = BuilderGeneratorHarness.Run(Source, null, entries: "Few");

        var error = Assert.Single(run.WithId("RASK396"));

        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("All", error.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("Used", error.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("private static global::Demo.Card Card =>", run.Source("RaskBuilderConsumerEntries.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chain_in_code_another_generator_wrote_is_RASK397_when_the_class_does_not_name_the_component()
    {
        const string page = """
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { }
            public partial class Card : Component { public string? Note { get; set; } }
            """;
        var compilation = EntryUseTests.CompileWithOtherGenerator(page);

        var found = await Analyze(compilation, "Used");

        Assert.Contains(found, static d => d.Id == "RASK397" && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task The_same_chain_is_not_RASK397_once_the_class_names_the_component_itself()
    {
        const string page = """
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { private string Own => nameof(Card); }
            public partial class Card : Component { public string? Note { get; set; } }
            """;
        var compilation = EntryUseTests.CompileWithOtherGenerator(page);

        var found = await Analyze(compilation, "Used");

        Assert.DoesNotContain(found, static d => d.Id == "RASK397");
    }

    [Fact]
    public async Task Without_the_Used_switch_no_chain_is_reported_as_RASK397()
    {
        const string page = """
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { }
            public partial class Card : Component { public string? Note { get; set; } }
            """;
        var compilation = EntryUseTests.CompileWithOtherGenerator(page, entries: null);

        var found = await Analyze(compilation, null);

        Assert.DoesNotContain(found, static d => d.Id == "RASK397");
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(Compilation compilation, string? entries) =>
        await compilation
            .WithAnalyzers([new EntryNotGivenAnalyzer()], new AnalyzerOptions([], BuilderGeneratorHarness.SurfaceOptions(entries)))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
}
