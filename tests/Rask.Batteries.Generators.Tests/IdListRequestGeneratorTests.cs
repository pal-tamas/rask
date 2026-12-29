namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A list of ids an entry is handed is one member of its request, read off the collection of its name whose rows hold such an
///     id; where they hold two, or the step's list says nothing of which, nothing is guessed.
/// </summary>
public class IdListRequestGeneratorTests
{
    private const string Depot = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;

        namespace Shop;

        public readonly partial record struct PumpId(Guid Value);

        public sealed partial class Pump : Aggregate<PumpId>
        {
        }

        public sealed partial class Depot : Aggregate<Guid>
        {
            public HasMany<DepotPump> Pumps { get; } = [];
            public HasMany<Hose> Hoses { get; } = [];

            public void Draw(IReadOnlyList<PumpId> pumps) { }
            public void Keep(PumpId[] pumpIds) { }
            public void Try(List<PumpId> spares) { }
            public void Couple(IReadOnlyList<PumpId> hoses) { }
        }

        public sealed partial class DepotPump : Entity<int>
        {
            public PumpId Pump { get; private set; }
            public int Order { get; private set; }
        }

        public sealed partial class Hose : Entity<int>
        {
            public PumpId From { get; private set; }
            public PumpId To { get; private set; }
        }
        """;

    [Fact]
    public void The_member_holds_the_ids_themselves_and_is_read_off_the_collection_that_keeps_them()
    {
        var forms = Run().GeneratedSource("Shop.Depot.OperationForms");

        Assert.Contains("public global::System.Collections.Generic.List<global::Shop.PumpId> Pumps { get; set; } = [];", forms, StringComparison.Ordinal);
        Assert.Contains("Pumps = [.. global::System.Linq.Enumerable.Select(aggregate.Pumps, static __c => __c.Pump)]", forms, StringComparison.Ordinal);
        Assert.Contains("PumpIds = [.. global::System.Linq.Enumerable.Select(aggregate.Pumps, static __c => __c.Pump)]", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Spares = [.. ", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("PumpsRow", forms, StringComparison.Ordinal);
    }

    // Opened empty and saved, it would clear the collection it could not read.
    [Fact]
    public void A_collection_whose_rows_name_two_such_ids_gives_its_entry_no_request()
    {
        var run = Run();

        Assert.DoesNotContain("CoupleRequest", run.GeneratedSource("Shop.Depot.OperationForms"), StringComparison.Ordinal);
        Assert.Contains(" Couple(", run.GeneratedSource("Shop.Depot.Operations"), StringComparison.Ordinal);
    }

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(
            Depot,
            [new OperationGenerator(), new ModelInputGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
