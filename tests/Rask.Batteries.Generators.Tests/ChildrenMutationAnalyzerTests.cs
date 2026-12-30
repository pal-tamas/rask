using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK180: a HasMany&lt;TChild&gt; is changed, or cast to ICollection&lt;T&gt;, only by the type that declares it.</summary>
public class ChildrenMutationAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string inside, string elsewhere) =>
        ModelStateAnalyzerHarness.RunAsync(new ChildrenMutationAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Package;
            public sealed record PartSpec(Guid? Id);
            public sealed class SupplyPart : Entity<Guid>
            {
                public static SupplyPart For(PartSpec spec) => new();
            }
            public sealed class Supply : Aggregate<Guid>
            {
                public HasMany<SupplyPart> Parts { get; } = [];
                public BelongsToMany<Supply> Earlier { get; } = [];
                public HasOneOrMany<SupplyPart> Reserves { get; } = [];
                {{inside}}
                public sealed class Inner
                {
                    public void Take(Supply supply, SupplyPart part) => supply.Parts.Add(part);
                }
            }
            public static class SupplyReferences
            {
                public static void Set(this BelongsToMany<Supply> references, IEnumerable<Guid> ids) { }
            }
            public static class Elsewhere
            {
                {{elsewhere}}
            }
            """);

    [Fact]
    public async Task Every_change_inside_the_aggregate_and_its_nested_types_is_fine()
    {
        var diagnostics = await Run(
            """
            public void Take(SupplyPart part) => Parts.Add(part);
            public bool Release(SupplyPart part) => this.Parts.Remove(part);
            public void TakeFrom(Supply other) => other.Parts.Add(other.Parts[0]);
            public void TakeAll(List<SupplyPart> parts) => parts.ForEach(Parts.Add);
            public void TakeMany(List<SupplyPart> parts) => Parts.Add(parts);
            public int Drop() => Parts.RemoveAll(p => p.Id == Guid.Empty);
            public void Empty() => Parts.Clear();
            public ICollection<SupplyPart> AsCollection() => Parts;
            """,
            "");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Add_called_from_outside_the_aggregate_is_RASK180()
    {
        var diagnostic = Assert.Single(await Run("", "public static void Take(Supply s, SupplyPart p) => s.Parts.Add(p);"));

        Assert.Equal("RASK180", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("s.Parts.Add(p)", diagnostic.Flagged());
        Assert.Contains("'Add' changes the children of 'Supply' from outside it", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    // The Set of ids is the build's, an extension of the list.
    [Theory]
    [InlineData("s.Earlier.Add(BelongsTo.Of<Supply, Guid>(id))")]
    [InlineData("s.Earlier.Set(new[] { id })")]
    [InlineData("s.Earlier.Clear()")]
    [InlineData("s.Reserves.Clear()")]
    public async Task A_list_of_references_and_one_that_holds_one_at_least_are_changed_inside_alone(string change)
    {
        var outside = await Run("", "public static void Change(Supply s, Guid id) => " + change + ";");
        var inside = await Run("public static void Change(Supply s, Guid id) => " + change + ";", "");

        Assert.Equal(change, Assert.Single(outside).Flagged());
        Assert.Empty(inside);
    }

    [Fact]
    public async Task Remove_handed_over_as_a_delegate_from_outside_is_RASK180()
    {
        var diagnostic = Assert.Single(await Run(
            "", "public static void Drop(Supply s, List<SupplyPart> p) => p.ForEach(x => s.Parts.Remove(x));"));

        Assert.Equal("RASK180", diagnostic.Id);
        Assert.Contains("'Remove'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Children_held_in_a_local_are_RASK180_even_inside_the_aggregate()
    {
        var diagnostic = Assert.Single(await Run("public void Take(SupplyPart p) { var parts = Parts; parts.Add(p); }", ""));

        Assert.Contains("read through a local", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static void M(Supply s, List<SupplyPart> p) => s.Parts.Add(p);", "Add")]
    [InlineData("public static int M(Supply s) => s.Parts.RemoveAll(p => true);", "RemoveAll")]
    [InlineData("public static void M(Supply s) => s.Parts.Clear();", "Clear")]
    public async Task Each_mutator_called_from_outside_the_aggregate_is_RASK180(string elsewhere, string mutator)
    {
        var diagnostics = await Run("", elsewhere);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK180", diagnostic.Id);
        Assert.Contains("'" + mutator + "' changes the children of 'Supply'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static void M(Supply s, SupplyPart p) => ((ICollection<SupplyPart>)s.Parts).Add(p);")]
    [InlineData("public static void M(Supply s) { Fill(s.Parts); static void Fill(ICollection<SupplyPart> into) { } }")]
    public async Task A_cast_to_ICollection_from_outside_the_aggregate_is_RASK180(string elsewhere)
    {
        var diagnostics = await Run("", elsewhere);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Contains("'ICollection<SupplyPart>' changes the children of 'Supply'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Children_in_a_collection_expression_starting_the_aggregates_own_HasMany_or_held_by_no_member_are_fine()
    {
        var diagnostics = await Run(
            """
            public HasMany<SupplyPart> Spares { get; } = [SupplyPart.For(new PartSpec(null)), SupplyPart.For(new PartSpec(null))];
            public HasMany<SupplyPart> Seals { get; }
            public Supply(SupplyPart seal) => Seals = [seal];
            public static HasMany<SupplyPart> None() => [];
            """,
            """
            public static HasMany<SupplyPart> Nothing() => [];
            public static HasMany<SupplyPart> Made(SupplyPart p) => [p];
            public static int Count(SupplyPart p) { HasMany<SupplyPart> parts = [p]; return parts.Count; }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Children_in_a_collection_expression_starting_another_types_HasMany_are_RASK180()
    {
        var diagnostics = await Run(
            "public HasMany<SupplyPart> Loose { get; init; } = [];",
            "public static Supply Made(SupplyPart p) => new() { Loose = [p] };");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("[p]", diagnostic.Flagged());
        Assert.Contains("'[…]' changes the children of 'Supply'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reads_from_outside_are_not_reported()
    {
        var diagnostics = await Run(
            "",
            """
            public static int Count(Supply s) => s.Parts.Count;
            public static SupplyPart First(Supply s) => s.Parts[0];
            public static IEnumerable<SupplyPart> All(Supply s) => s.Parts;
            public static IReadOnlyList<SupplyPart> List(Supply s) => s.Parts;
            """);

        Assert.Empty(diagnostics);
    }
}
