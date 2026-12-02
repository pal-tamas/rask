using System.Globalization;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c> of another aggregate: registered as the parent's
///     dependents when the <c>Transaction</c> names it back, and RASK222 — never RASK087 — when it cannot be.
/// </summary>
public class DependentsGeneratorTests
{
    private const string Header = """
        using System;
        using System.Linq;
        using Rask.Data;
        namespace Ledger;

        """;

    private const string File = """
        public sealed class TransactionFile : Aggregate<Guid>, IDeletable
        {
            public HasMany<Transaction> Transactions { get; } = [];
        }

        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            Header + source,
            [new BelongsToGenerator(), new DependentsGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static List<string> Rask222(GeneratorRun run) =>
        [.. run.Diagnostics.Where(static d => d.Id == "RASK222").Select(static d => d.GetMessage(CultureInfo.InvariantCulture))];

    [Fact]
    public void A_HasMany_of_an_aggregate_that_names_it_back_is_registered_as_its_dependents_once_the_assembly_loads()
    {
        var run = Run(File + """
            public sealed class Transaction : Aggregate<Guid>, IDeletable
            {
                public BelongsTo<TransactionFile>? File { get; private set; }
            }
            """);

        var registration = run.GeneratedSource("Ledger.TransactionFile.Dependents");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK087" or "RASK222");
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", registration, StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareDependents<global::Ledger.TransactionFile, global::Ledger.Transaction>(\"Transactions\", static parent => parent.Transactions);",
            registration,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_dependents_are_counted_with_an_awaited_query_and_a_HasMany_of_children_keeps_LINQs_Count()
    {
        var run = Run(File + """
            public sealed class Transaction : Aggregate<Guid>, IDeletable
            {
                public BelongsTo<TransactionFile>? File { get; private set; }
                public BelongsTo<TransactionFile>? HeldBy { get; private set; }
                public decimal Litres { get; private set; }
            }

            public sealed class Order : Aggregate<Guid>
            {
                public HasMany<OrderLine> Lines { get; } = [];

                public int Big() => Lines.Count(l => l.Quantity > 10);
            }

            public sealed class OrderLine : Entity<Guid>
            {
                public int Quantity { get; private set; }
            }

            public static class Asks
            {
                public static async System.Threading.Tasks.Task<int> Held(TransactionFile file) =>
                    await file.Transactions.Count(t => t.Litres > 0) + (await file.Transactions.Any() ? 1 : 0);
            }
            """);

        var errors = run.GeneratedCompileErrors();

        Assert.Empty(errors);
        Assert.Contains(Rask222(run), static m => m.Contains("names TransactionFile 2 times (File, HeldBy)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_dependent_that_names_no_parent_is_RASK222_with_the_reference_to_declare_and_not_RASK087()
    {
        var run = Run(File + """
            public sealed class Transaction : Aggregate<Guid>, IDeletable
            {
                public decimal Litres { get; private set; }
            }
            """);

        var message = Assert.Single(Rask222(run));

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK087");
        Assert.Contains("'TransactionFile.Transactions' holds 'Transaction', an aggregate of its own, as its dependents", message, StringComparison.Ordinal);
        Assert.Contains("declare 'public BelongsTo<TransactionFile>? TransactionFile { get; private set; }' on Transaction", message, StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Ledger.TransactionFile.Dependents"));
    }

    [Fact]
    public void A_dependent_a_deletable_parent_could_not_delete_is_RASK222()
    {
        var run = Run(File + """
            public sealed class Transaction : Aggregate<Guid>
            {
                public BelongsTo<TransactionFile>? File { get; private set; }
            }
            """);

        var message = Assert.Single(Rask222(run));

        Assert.Contains("'Transaction' is never deleted", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_soft_deleted_dependent_of_a_parent_deleted_for_real_is_RASK222()
    {
        var run = Run(File + """
            public sealed class Transaction : Aggregate<Guid>, ISoftDeletes
            {
                public BelongsTo<TransactionFile>? File { get; private set; }
            }
            """);

        var message = Assert.Single(Rask222(run));

        Assert.Contains("say ISoftDeletes on TransactionFile too", message, StringComparison.Ordinal);
    }
}
