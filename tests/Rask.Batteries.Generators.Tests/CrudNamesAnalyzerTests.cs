using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK138, RASK173 and RASK357: an aggregate's writes carry the CRUD names, and its create is a public opener.</summary>
public class CrudNamesAnalyzerTests
{
    // An aggregate with the members given, its generated factory entry written by hand, and a form that takes it.
    private static string Source(string traits, string members, string form = "") => $$"""
        using System;
        using System.CodeDom.Compiler;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop;
        public sealed class Supply : Aggregate<Guid>, IVersioned{{traits}}
        {
            private Supply() { }
            public string Note { get; private set; } = "";
        {{members}}
        }
        public static class SupplyOperations
        {
            extension(Supply)
            {
                [GeneratedCode("Rask.Operations", "1")]
                public static Task<Guid> Register(string note, CancellationToken cancellationToken = default) => Task.FromResult(Guid.Empty);
            }
        }
        public static class Form
        {
            public static int For(Func<string, CancellationToken, Task<Guid>> operation) => 0;
        }
        public static class Page
        {
            public static int Run() => {{(form.Length == 0 ? "0" : form)}};
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyze(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new CrudNamesAnalyzer(), source);

    [Fact]
    public async Task An_aggregate_with_its_Update_and_a_step_of_its_own_is_told_nothing()
    {
        var diagnostics = await Analyze(Source(
            "",
            "public void Update(string note) => Note = note;\n    public void Submit() => Note += \"!\";"));

        Assert.DoesNotContain(diagnostics, static d => d.Id is "RASK136" or "RASK137" or "RASK138");
    }

    [Fact]
    public async Task A_main_edit_named_Change_is_RASK138_renamed_to_Update()
    {
        var diagnostics = await Analyze(Source("", "public void Change(string note) => Note = note;"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK138");
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal("Change", diagnostic.Flagged());
        Assert.Equal("Update", diagnostic.Properties[CrudNamesAnalyzer.NewNameProperty]);
        Assert.Contains("'Supply.Change' is the main edit a form makes — name it 'Update'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_factory_a_form_takes_under_another_name_is_RASK138_renamed_to_Create()
    {
        var diagnostics = await Analyze(Source(
            "", "public static Task<Supply> Register(string note) => Create<Supply>(() => new Supply { Note = note });", "Form.For(Supply.Register)"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK138");
        Assert.Equal("Supply.Register", diagnostic.Flagged());
        Assert.Equal("Register", diagnostic.Properties[CrudNamesAnalyzer.OldNameProperty]);
        Assert.Equal("Create", diagnostic.Properties[CrudNamesAnalyzer.NewNameProperty]);
    }

    [Fact]
    public async Task A_factory_no_form_takes_keeps_its_name()
    {
        var diagnostics = await Analyze(Source("", "public static Task<Supply> Register(string note) => Create<Supply>(() => new Supply { Note = note });"));

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK138");
    }

    [Theory]
    [InlineData("public")]
    [InlineData("internal")]
    public async Task A_static_method_the_caller_sees_that_hands_back_an_unsaved_aggregate_is_RASK173(string accessibility)
    {
        var diagnostics = await Analyze(Source("", accessibility + " static Supply Create(string note) => new() { Note = note };"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK173");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("is a " + accessibility + " static method that returns a Supply without going through the base Create", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply { Note = note });")]
    [InlineData("public static Task<Supply> Create(string note) => Create<Supply>(async () => { await Task.Yield(); return new Supply { Note = note }; });")]
    public async Task A_public_opener_is_neither_RASK173_nor_RASK357(string opener)
    {
        var diagnostics = await Analyze(Source("", opener));

        Assert.DoesNotContain(diagnostics, static d => d.Id is "RASK173" or "RASK357");
    }

    [Fact]
    public async Task A_private_factory_is_RASK357_as_it_is_no_entry_any_more()
    {
        var diagnostics = await Analyze(Source("", "private static Supply Create(string note) => new() { Note = note };"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK357");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "'Supply.Create' is a private factory, which is no entry any more — make it the public opener: 'public static Task<Supply> Create(…) => Create<Supply>(() => …);'",
            diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_private_builder_the_opener_calls_is_a_helper_and_not_RASK357()
    {
        var diagnostics = await Analyze(Source("", """
            private static Supply Built(string note) => new() { Note = note };
                public static Task<Supply> Create(string note) => Create<Supply>(() => Built(note));
            """));

        Assert.DoesNotContain(diagnostics, static d => d.Id is "RASK173" or "RASK357");
    }

    [Fact]
    public async Task A_table_of_infrastructure_is_left_alone()
    {
        var diagnostics = await Analyze(Source(", IInfrastructure", "public static Supply Create(string note) => new() { Note = note };\n    public void Update(string note) => Note = note;"));

        Assert.Empty(diagnostics);
    }
}
