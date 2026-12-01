using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK136, RASK137, RASK138 and RASK173: an aggregate's writes carry the CRUD names, the factory private.</summary>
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
    public async Task An_IUpdatable_aggregate_with_no_Update_and_children_no_default_can_sync_is_RASK136()
    {
        var diagnostics = await Analyze(Source(", IUpdatable", """
            private readonly System.Collections.Generic.List<SupplyPart> _parts = [];
            public System.Collections.Generic.IReadOnlyList<SupplyPart> Parts => _parts;
            public void Close() => Note = "closed";
            }
            public sealed class SupplyPart : Entity<Guid>
            {
                public int Quantity { get; private set; }
            """));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK136");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Supply", diagnostic.Flagged());
    }

    [Fact]
    public async Task An_IUpdatable_aggregate_with_no_Update_gets_one_generated_and_is_no_RASK136()
    {
        var diagnostics = await Analyze(Source(", IUpdatable", "public void Close() => Note = \"closed\";"));

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK136");
    }

    [Fact]
    public async Task An_aggregate_whose_public_Update_has_no_marker_is_told_to_add_it_by_RASK137()
    {
        var diagnostics = await Analyze(Source("", "public void Update(string note) => Note = note;"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK137");
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Update", diagnostic.Flagged());
    }

    [Fact]
    public async Task An_updatable_aggregate_with_its_Update_and_a_step_of_its_own_is_neither()
    {
        var diagnostics = await Analyze(Source(
            ", IUpdatable",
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
            "", "private static Supply Register(string note) => new() { Note = note };", "Form.For(Supply.Register)"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK138");
        Assert.Equal("Supply.Register", diagnostic.Flagged());
        Assert.Equal("Register", diagnostic.Properties[CrudNamesAnalyzer.OldNameProperty]);
        Assert.Equal("Create", diagnostic.Properties[CrudNamesAnalyzer.NewNameProperty]);
    }

    [Fact]
    public async Task A_factory_no_form_takes_keeps_its_name()
    {
        var diagnostics = await Analyze(Source("", "private static Supply Register(string note) => new() { Note = note };"));

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK138");
    }

    [Theory]
    [InlineData("public")]
    [InlineData("internal")]
    public async Task A_factory_that_is_not_private_is_RASK173(string accessibility)
    {
        var diagnostics = await Analyze(Source("", accessibility + " static Supply Create(string note) => new() { Note = note };"));

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK173");
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("is a " + accessibility + " factory", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_of_infrastructure_is_left_alone()
    {
        var diagnostics = await Analyze(Source(", IInfrastructure", "public static Supply Create(string note) => new() { Note = note };\n    public void Update(string note) => Note = note;"));

        Assert.Empty(diagnostics);
    }
}
