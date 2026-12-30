using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK319–321: the aggregate boundary, guarded by the build — a part is never another aggregate, an entity has one
///     parent, and a delete cascades only inside its own aggregate.
/// </summary>
public class AggregateBoundaryAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string model) =>
        ModelStateAnalyzerHarness.RunAsync(new AggregateBoundaryAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Package;
            {{model}}
            """);

    private const string Stands = """
        public sealed class Shelf : Entity<Guid>
        {
            public Guid StandId { get; private set; }
        }
        public sealed class Stand : Aggregate<Guid>
        {
            public HasMany<Shelf> Shelves { get; } = [];
            public static void Configure(EntityTypeBuilder<Stand> b) =>
                b.HasMany(p => p.Shelves).WithOne().HasForeignKey(p => p.StandId).OnDelete(DeleteBehavior.Cascade);
        }
        """;

    [Fact]
    public async Task A_HasMany_of_another_aggregate_is_a_RASK319_error_naming_BelongsTo()
    {
        var diagnostics = await Run("""
            public sealed class Transaction : Aggregate<Guid> { }
            public sealed class TransactionFile : Aggregate<Guid>
            {
                public HasMany<Transaction> Transactions { get; } = [];
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(AggregateBoundaryAnalyzer.AggregateHeldId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "'TransactionFile.Transactions' is a HasMany<Transaction>, and Transaction is its own aggregate: reference it with BelongsTo on the side that belongs, or refer to several of them with BelongsToMany<Transaction>",
            diagnostic.GetMessage());
        Assert.Equal("Transactions", diagnostic.Flagged());
    }

    [Fact]
    public async Task A_HasOneOrMany_of_another_aggregate_is_too_and_a_list_of_references_to_it_is_not()
    {
        var diagnostics = await Run("""
            public sealed class Transaction : Aggregate<Guid> { }
            public sealed class TransactionFile : Aggregate<Guid>
            {
                public HasOneOrMany<Transaction> Transactions { get; } = [];
                public BelongsToMany<Transaction> Seen { get; } = [];
                public BelongsToOneOrMany<Transaction> Kept { get; } = [];
            }
            """);

        Assert.Equal("Transactions", Assert.Single(diagnostics).Flagged());
    }

    [Fact]
    public async Task Parts_inside_one_aggregate_and_their_own_cascade_are_fine()
    {
        var diagnostics = await Run(Stands);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_entity_two_parents_list_is_a_RASK320_error_at_each_parent()
    {
        var diagnostics = await Run("""
            public sealed class Chip : Entity<Guid> { }
            public sealed class Driver : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = [];
            }
            public sealed class Vehicle : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = [];
            }
            """);

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal(AggregateBoundaryAnalyzer.ManyParentsId, d.Id));
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.StartsWith(
            "'Chip' is held by 'Driver.Chips' and 'Vehicle.Chips' — an entity is the part of one parent",
            diagnostics[0].GetMessage(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_child_types_of_the_same_shape_under_two_parents_are_no_RASK320()
    {
        var diagnostics = await Run("""
            public sealed class DriverChip : Entity<Guid> { }
            public sealed class VehicleChip : Entity<Guid> { }
            public sealed class Driver : Aggregate<Guid>
            {
                public HasMany<DriverChip> Chips { get; } = [];
            }
            public sealed class Vehicle : Aggregate<Guid>
            {
                public HasMany<VehicleChip> Chips { get; } = [];
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_cascade_from_one_aggregate_s_part_to_another_aggregate_is_a_RASK321_error()
    {
        var diagnostics = await Run("""
            public sealed class Transaction : Aggregate<Guid> { }
            public sealed class RebateClaim : Entity<Guid>
            {
                public BelongsTo<Transaction> Transaction { get; private set; }
                public static void Configure(EntityTypeBuilder<RebateClaim> b) =>
                    b.Reference(c => c.Transaction).OnDelete(DeleteBehavior.Cascade);
            }
            public sealed class Rebate : Aggregate<Guid>
            {
                public HasMany<RebateClaim> Claims { get; } = [];
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(AggregateBoundaryAnalyzer.CascadeAcrossId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "'OnDelete(DeleteBehavior.Cascade)' cascades a delete between 'RebateClaim' (aggregate Rebate) and "
            + "'Transaction' (aggregate Transaction) — across aggregates a non-null reference refuses the delete, and a "
            + "nullable one is cleared by the deleted aggregate's event: drop the OnDelete(DeleteBehavior.Cascade)",
            diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_client_cascade_to_another_aggregate_s_part_is_RASK321_too()
    {
        var diagnostics = await Run(Stands + """
            public sealed class YardPlace : Entity<Guid>
            {
                public Guid ShelfId { get; private set; }
                public static void Configure(EntityTypeBuilder<YardPlace> b) =>
                    b.HasOne<Shelf>().WithMany().HasForeignKey(t => t.ShelfId).OnDelete(DeleteBehavior.ClientCascade);
            }
            public sealed class Yard : Aggregate<Guid>
            {
                public HasMany<YardPlace> Shelves { get; } = [];
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(AggregateBoundaryAnalyzer.CascadeAcrossId, diagnostic.Id);
        Assert.Contains("between 'YardPlace' (aggregate Yard) and 'Shelf' (aggregate Stand)", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reference_across_aggregates_that_refuses_the_delete_is_fine()
    {
        var diagnostics = await Run("""
            public sealed class Transaction : Aggregate<Guid> { }
            public sealed class Invoice : Aggregate<Guid>
            {
                public BelongsTo<Transaction> Transaction { get; private set; }
                public static void Configure(EntityTypeBuilder<Invoice> b) =>
                    b.Reference(i => i.Transaction).OnDelete(DeleteBehavior.NoAction);
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_HasOne_of_another_aggregate_only_reads_the_row_naming_it_and_is_fine()
    {
        var diagnostics = await Run("""
            public sealed class Folio : Aggregate<Guid>
            {
                public HasOne<FolioScan> Scan { get; }
            }
            public sealed class FolioScan : Aggregate<Guid>
            {
                public BelongsTo<Folio> Folio { get; private set; }
            }
            """);

        Assert.Empty(diagnostics);
    }
}
