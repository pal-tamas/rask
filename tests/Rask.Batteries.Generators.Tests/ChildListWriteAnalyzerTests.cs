using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK309: only the generated Update writes an aggregate's whole list of children.</summary>
public class ChildListWriteAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string inside) =>
        ModelStateAnalyzerHarness.RunAsync(new ChildListWriteAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using Rask.Data;
            namespace Package;
            public sealed record PartRow(Guid? Id);
            public sealed class SupplyPart : Entity<Guid>
            {
                public static SupplyPart For(PartRow row) => new();
            }
            public sealed class Supply : Aggregate<Guid>
            {
                public HasMany<SupplyPart> Parts { get; } = [];
                public List<SupplyPart> Spares { get; private set; } = [];
                public List<string> Notes { get; private set; } = [];
                {{inside}}
            }
            """);

    [Fact]
    public async Task The_aggregates_own_verbs_and_starting_its_children_are_fine()
    {
        var diagnostics = await Run(
            """
            public Supply(List<SupplyPart> spares) => Spares = spares;
            public void Take(SupplyPart part) => Parts.Add(part);
            public bool Release(SupplyPart part) => Parts.Remove(part);
            public void Empty() => Parts.Clear();
            public void Note(string note) => Notes = [.. Notes, note];
            public void Spare(SupplyPart part) => Spares = [.. Spares, part];
            public void Unspare(SupplyPart part) => Spares = [.. Spares.Where(p => p != part)];
            public static Supply Made(List<SupplyPart> spares) => new(spares) { Spares = spares };
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_member_holding_children_assigned_in_a_method_is_RASK309()
    {
        var diagnostic = Assert.Single(await Run("public void Change(List<PartRow> rows) => Spares = rows.Select(SupplyPart.For).ToList();"));

        Assert.Equal("RASK309", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Spares = rows.Select(SupplyPart.For).ToList()", diagnostic.Flagged());
        Assert.Contains("'Spares = …' writes the whole list of Supply's children by hand", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_holding_children_refilled_from_rows_is_RASK309()
    {
        var diagnostic = Assert.Single(await Run("public void Change(List<SupplyPart> rows) => Spares = [.. rows];"));

        Assert.Equal("Spares = [.. rows]", diagnostic.Flagged());
    }

    [Theory]
    [InlineData("public void Change(List<PartRow> rows) => GeneratedModelWrites.Children(Parts, rows, static r => r.Id, SupplyPart.For, static (_, _) => { });", "GeneratedModelWrites.Children")]
    [InlineData("public void Link(List<Guid> ids) => GeneratedModelWrites.Links(Parts, ids, static p => p.Id, static _ => new SupplyPart());", "GeneratedModelWrites.Links")]
    public async Task The_generated_Updates_own_list_write_called_by_hand_is_RASK309(string inside, string call)
    {
        var diagnostic = Assert.Single(await Run(inside));

        Assert.Equal("RASK309", diagnostic.Id);
        Assert.Contains("'" + call + "' writes the whole list of Supply's children", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
