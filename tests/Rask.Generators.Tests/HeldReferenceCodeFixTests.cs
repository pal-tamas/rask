using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK269 / RASK196 quick-fix: another aggregate's id held by hand — a typed id (RASK269) or a plain key (RASK196) —
///     becomes one <c>References&lt;X&gt;</c>, and every use of the id follows it — Fix all converts a whole model in one pass.
/// </summary>
public class HeldReferenceCodeFixTests
{
    private static string Source(string members, string shift = "public sealed class Shift : Aggregate<Guid>") => $$"""
        using System;
        using Rask.Data;
        namespace Fleet;
        public readonly partial record struct VehicleId(int Value);
        public sealed class Vehicle : Aggregate<VehicleId>;
        public sealed class Driver : Aggregate<int>;
        {{shift}}
        {
            {{members}}
        }
        """;

    // The shape TA's pairing of a pump and a vehicle has: two optional references, one nulled out when its row goes, both
    // under the column names of an existing database, an index over both, and a query by one.
    private const string Pairing = """
        using System;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public readonly partial record struct PumpId(Guid Value);
        public readonly partial record struct VehicleId(Guid Value);
        public sealed class Pump : Aggregate<PumpId>;
        public sealed class Vehicle : Aggregate<VehicleId>;
        public sealed class Pairing : Aggregate<Guid>
        {
            public PumpId? PumpId { get; private set; }

            public VehicleId? VehicleId { get; private set; }

            public void Pair(PumpId pump, VehicleId vehicle)
            {
                PumpId = pump;
                VehicleId = vehicle;
            }

            public void Unpair() => VehicleId = null;

            public bool Pairs(VehicleId vehicle) => VehicleId == vehicle;

            public string Label => VehicleId.HasValue ? VehicleId.Value.ToString() : "";

            public static void Configure(EntityTypeBuilder<Pairing> b)
            {
                b.Property(p => p.PumpId).HasColumnName("pumpId");
                b.Property(p => p.VehicleId).HasColumnName("vehicleId");
                b.HasOne<Pump>().WithMany().HasForeignKey(p => p.PumpId).OnDelete(DeleteBehavior.NoAction);
                b.HasOne<Vehicle>().WithMany().HasForeignKey(p => p.VehicleId).OnDelete(DeleteBehavior.SetNull);
                b.HasIndex(p => p.VehicleId);
                b.HasIndex(p => new { p.PumpId, p.VehicleId }).IsUnique();
            }
        }
        public static class Pairings
        {
            public static IQueryable<Pairing> Of(IQueryable<Pairing> all, VehicleId vehicle) => all.Where(p => p.VehicleId == vehicle);

            public static IQueryable<Pairing> Unpaired(IQueryable<Pairing> all) => all.Where(p => p.PumpId == null);

            public static PumpId? PumpOf(Pairing pairing) => pairing.PumpId;
        }
        """;

    private static Task<string> Fix(string id, string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new HeldReferenceAnalyzer(), new HeldReferenceCodeFixProvider(), id, source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

    private static Task<string> FixAll(string id, string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new HeldReferenceAnalyzer(), new HeldReferenceCodeFixProvider(), id, source,
            "Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static Task<bool> Offered(string id, string source) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new HeldReferenceAnalyzer(), new HeldReferenceCodeFixProvider(), id, source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

    [Fact]
    public async Task The_RASK269_fix_turns_a_stored_typed_id_into_the_reference_its_assignments_and_its_reads_alike()
    {
        var source = Source("""
            public VehicleId? VehicleId { get; private set; }

            public void Take(VehicleId vehicle) => VehicleId = vehicle;

            public void Drop() => VehicleId = null;

            public VehicleId? Taken() => VehicleId;
            """);

        var fixed_ = await Fix("RASK269", source);

        Assert.Contains("public References<Vehicle>? Vehicle { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void Take(VehicleId vehicle) => Vehicle = vehicle;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void Drop() => Vehicle = null;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public VehicleId? Taken() => Vehicle?.Id;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("VehicleId? VehicleId", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("VehicleId =", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public VehicleId? Truck { get; private set; }")]
    [InlineData("public VehicleId? VehicleId { get; private set; } public string Vehicle => \"\";")]
    public async Task The_RASK269_fix_is_not_offered_where_the_reference_would_move_the_column_or_its_name_is_taken(string members)
    {
        var source = Source(members);

        var offered = await Offered("RASK269", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task The_fix_turns_a_nullable_id_into_an_optional_References_and_its_assignment_into_the_references()
    {
        var source = Source("""
            /// <summary>The car on the shift.</summary>
            public VehicleId? CarId { get; private set; }

            public void Take(VehicleId car) => CarId = car;
            """);

        var fixed_ = await Fix("RASK269", source);

        Assert.Contains("public sealed class Shift : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains("/// <summary>The car on the shift.</summary>", fixed_, StringComparison.Ordinal);
        Assert.Contains("public References<Vehicle>? Car { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void Take(VehicleId car) => Car = car;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("CarId", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_turns_a_required_plain_key_and_its_navigation_into_one_required_References_made_with_Of()
    {
        var source = Source("""
            public int DriverId { get; private set; }
            public Driver? Driver { get; private set; }
            public void Drive(int driver) => DriverId = driver;
            """);

        var fixed_ = await Fix("RASK196", source);

        Assert.Contains("public References<Driver> Driver { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("Driver = References.Of<Driver, int>(driver);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Driver? Driver", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("DriverId", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_converts_a_pairing_its_configuration_and_its_queries_in_one_pass()
    {
        var fixed_ = await FixAll("RASK269", Pairing);

        Assert.Contains("public References<Pump>? Pump { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public References<Vehicle>? Vehicle { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("Pump = pump;", fixed_, StringComparison.Ordinal);
        Assert.Contains("Vehicle = vehicle;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void Unpair() => Vehicle = null;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public bool Pairs(VehicleId vehicle) => Vehicle == vehicle;", fixed_, StringComparison.Ordinal);
        Assert.Contains("(Vehicle?.Id).HasValue ? (Vehicle?.Id).Value.ToString()", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(p => p.Pump).HasColumnName(\"pumpId\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(p => p.Vehicle).HasColumnName(\"vehicleId\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Reference(p => p.Vehicle).OnDelete(DeleteBehavior.SetNull);", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.HasIndex(p => new { p.Pump, p.Vehicle }).IsUnique();", fixed_, StringComparison.Ordinal);
        Assert.Contains("all.Where(p => p.Vehicle == vehicle)", fixed_, StringComparison.Ordinal);
        Assert.Contains("all.Where(p => p.Pump == null)", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> pairing.Pump?.Id;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasOne", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasIndex(p => p.Vehicle)", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("PumpId =", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain(".VehicleId", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK269_fix_turns_a_stored_id_of_another_aggregates_child_into_a_References_to_the_child()
    {
        const string source = """
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fleet;
            public readonly partial record struct PistolId(int Value);
            public sealed class Pump : Aggregate<Guid>
            {
                public HasMany<Pistol> Pistols { get; } = [];
            }
            public sealed class Pistol : Entity<PistolId>;
            public sealed class Fueling : Aggregate<Guid>
            {
                public PistolId PistolId { get; private set; }

                public decimal Litres { get; private set; }

                public void CountAt(PistolId pistol) => PistolId = pistol;

                public static void Configure(EntityTypeBuilder<Fueling> b)
                {
                    b.Property(f => f.Litres).HasPrecision(9, 2);
                    b.HasOne<Pistol>().WithMany().HasForeignKey(f => f.PistolId).OnDelete(DeleteBehavior.NoAction);
                }
            }
            """;

        var fixed_ = await FixAll("RASK269", source);

        Assert.Contains("public References<Pistol> Pistol { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void CountAt(PistolId pistol) => Pistol = pistol;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasOne", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("PistolId PistolId", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[System.ComponentModel.DataAnnotations.Required] public int DriverId { get; private set; }")]
    [InlineData("public int DriverId { get; set; }")]
    [InlineData("public int DriverId { get; private set; } = 7;")]
    [InlineData("public int DriverId { get; private set; } public Driver? Driver { get; private set; } public string Name => Driver?.ToString() ?? \"\";")]
    [InlineData("public int DriverId { get; private set; } public string Field => nameof(DriverId);")]
    [InlineData("public int DriverId { get; private set; } public void Shift() => DriverId += 1;")]
    [InlineData("public int DriverId { get; private set; } public static System.Linq.IQueryable<int> Ids(System.Linq.IQueryable<Shift> q) => System.Linq.Queryable.Select(q, s => s.DriverId);")]
    public async Task The_fix_is_withheld_where_a_use_of_the_id_could_not_keep_its_meaning(string members)
    {
        var source = Source(members);

        var offered = await Offered("RASK196", source);

        Assert.False(offered);
    }
}
