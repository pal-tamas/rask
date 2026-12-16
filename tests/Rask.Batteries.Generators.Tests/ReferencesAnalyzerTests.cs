using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK195: a References loaded with the aggregate holding it. RASK269: another aggregate's typed id stored by hand, an
///     error. RASK196: another aggregate's plain key held by hand, where one References says the same. RASK135: a query
///     comparing one reference with another.
/// </summary>
public class ReferencesAnalyzerTests
{
    // No generator runs here: a reference is the plain property it is declared as.
    private const string Fleet = """
        using System;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;
        using Rask.Data;
        namespace Fleet;

        public readonly partial record struct VehicleId(int Value);

        public sealed class Vehicle : Aggregate<VehicleId>;

        public sealed class Driver : Aggregate<int>;

        public sealed class Depot : Aggregate<Guid>, ITenant;

        public sealed class Trip : Aggregate<Guid>
        {
            public HasMany<Leg> Legs { get; } = [];
        }

        public sealed class Leg : Entity<Guid>
        {
            public Guid TripId { get; private set; }
            public VehicleId VehicleId { get; private set; }
        }

        public sealed class Fueling : Aggregate<Guid>
        {
            public References<Vehicle>? Vehicle { get; private set; }
        }
        """;

    [Theory]
    [InlineData("IQueryable<Fueling> q) => q.Include(f => f.Vehicle)", "Include")]
    [InlineData("IQueryable<Trip> q) => q.Include(t => t.Legs).ThenInclude(l => l.Vehicle)", "ThenInclude")]
    public async Task Loading_the_other_aggregate_with_the_one_that_refers_to_it_is_refused_where_it_is_written(string call, string method)
    {
        var source = Fleet.Replace("public HasMany<Leg> Legs", "public HasMany<LegWith> Legs", StringComparison.Ordinal) + $$"""
            public sealed class LegWith : Entity<Guid>
            {
                public References<Vehicle> Vehicle { get; private set; }
            }
            public static class Reads
            {
                public static object Load({{call}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReferencesLoadAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK195", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.StartsWith($"'{method}' loads '", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("read it through its read face", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Including_a_child_list_or_reading_the_id_is_not_RASK195()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static object Load(IQueryable<Trip> q) => q.Include(t => t.Legs);
                public static object? Id(Fueling f) => f.Vehicle?.Key;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReferencesLoadAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("public int DriverId { get; private set; }", "'Shift.DriverId' holds the id of a 'Driver' by hand — declare 'public References<Driver> Driver { get; private set; }'")]
    [InlineData("public int? RelieverDriverId { get; private set; }", "declare 'public References<Driver>? RelieverDriver { get; private set; }'")]
    [InlineData("public int DriverId { get; private set; } public Driver? Driver { get; private set; }", "declare 'public References<Driver> Driver { get; private set; }'")]
    public async Task Another_aggregates_id_held_by_hand_is_RASK196(string members, string message)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
        Assert.Equal("RASK196", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_child_storing_another_aggregates_typed_id_is_RASK269_but_not_its_way_back_to_its_root()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK269", diagnostic.Id);
        Assert.Equal("VehicleId", diagnostic.Flagged());
        Assert.Contains("'Leg.VehicleId'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public VehicleId? CarId { get; private set; }", "'Shift.CarId' stores the id of the aggregate 'Vehicle' — store a reference to another aggregate, or to a child of one, as References<Vehicle>: declare 'public References<Vehicle>? Car { get; private set; }'")]
    [InlineData("public VehicleId VehicleId { get; }", "declare 'public References<Vehicle> Vehicle { get; private set; }'")]
    [InlineData("public VehicleId VehicleId { get; init; }", "declare 'public References<Vehicle> Vehicle { get; private set; }'")]
    [InlineData("public VehicleId? Truck { get; private set; }", "declare 'public References<Vehicle>? Truck { get; private set; }', and keep its column with b.Property(x => x.Truck).HasColumnName(\"Truck\")")]
    [InlineData("public VehicleId? VehicleId { get; private set; } public string Vehicle => \"\";", "declare 'public References<Vehicle>? Vehicle { get; private set; }'")]
    public async Task Another_aggregates_typed_id_stored_on_an_aggregate_is_the_error_RASK269_whatever_it_is_called(string members, string message)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
        Assert.Equal("RASK269", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public VehicleId? CarId { get; private set; }", true)]
    [InlineData("public VehicleId? Truck { get; private set; }", false)]
    [InlineData("public VehicleId? VehicleId { get; private set; } public string Vehicle => \"\";", false)]
    public async Task RASK269_carries_the_quick_fix_only_where_the_reference_keeps_the_column_and_its_name_is_free(string members, bool carried)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
        Assert.Equal(carried, diagnostic.Properties.ContainsKey(HeldReferenceAnalyzer.NavigationProperty));
    }

    [Fact]
    public async Task An_abstract_entity_and_a_reference_to_another_row_of_the_same_aggregate_are_RASK269()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + """
            public abstract class ShiftBase : Aggregate<Guid>
            {
                public VehicleId? VehicleId { get; private set; }
            }
            public readonly partial record struct CrewId(int Value);
            public sealed class Crew : Aggregate<CrewId>
            {
                public CrewId? RelievedById { get; private set; }
            }
            """);

        Assert.Equal(
            ["RelievedById", "VehicleId"],
            diagnostics.Where(static d => d.Location.SourceSpan.Start > Fleet.Length && d.Id == "RASK269").Select(static d => d.Flagged()).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("public VehicleId Picked => default;")]
    [InlineData("public VehicleId Picked { get { return default; } }")]
    [InlineData("[System.ComponentModel.DataAnnotations.Schema.NotMapped] public VehicleId? Spare { get; set; }")]
    [InlineData("private VehicleId? Held { get; set; } public bool Holds => Held.HasValue;")]
    [InlineData("internal VehicleId? Held { get; set; }")]
    [InlineData("public static VehicleId Default { get; } = default;")]
    [InlineData("public Route Route { get; private set; } = new(default, 0);")]
    [InlineData("public System.Collections.Generic.List<VehicleId> Spares { get; } = [];")]
    [InlineData("public void Take(VehicleId vehicle) { var taken = vehicle; _ = taken; }")]
    [InlineData("public References<Vehicle>? Vehicle { get; private set; }")]
    [InlineData("public ShopId? HomeShopId { get; private set; }")]
    public async Task Computed_unmapped_static_and_value_object_members_parameters_and_the_tenant_are_not_RASK269(string members)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public sealed record Route(VehicleId Vehicle, int Km);
            public readonly partial record struct PistolId(int Value);
            public sealed class Pump : Aggregate<Guid>
            {
                public HasMany<Pistol> Pistols { get; } = [];
            }
            public sealed class Pistol : Entity<PistolId>;
            public readonly partial record struct ShopId(int Value);
            public sealed class Shop : Aggregate<ShopId>, ITenant;
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        Assert.DoesNotContain(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
    }

    [Theory]
    [InlineData("public PistolId? PistolId { get; private set; }", "'Shift.PistolId' stores the id of the child entity 'Pistol' — store a reference to another aggregate, or to a child of one, as References<Pistol>: declare 'public References<Pistol>? Pistol { get; private set; }'", true)]
    [InlineData("public PistolId CountedAt { get; private set; }", "declare 'public References<Pistol> CountedAt { get; private set; }', and keep its column with b.Property(x => x.CountedAt).HasColumnName(\"CountedAt\")", false)]
    public async Task Another_aggregates_childs_typed_id_is_the_error_RASK269_too(string members, string message, bool carried)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public readonly partial record struct PistolId(int Value);
            public sealed class Pump : Aggregate<Guid>
            {
                public HasMany<Pistol> Pistols { get; } = [];
            }
            public sealed class Pistol : Entity<PistolId>;
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
        Assert.Equal("RASK269", diagnostic.Id);
        Assert.Contains(message, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(carried, diagnostic.Properties.ContainsKey(HeldReferenceAnalyzer.NavigationProperty));
    }

    [Fact]
    public async Task An_aggregates_id_of_a_child_it_holds_itself_is_not_RASK269()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + """
            public readonly partial record struct PistolId(int Value);
            public sealed class Pump : Aggregate<Guid>
            {
                public HasMany<Pistol> Pistols { get; } = [];

                public PistolId? DefaultPistolId { get; private set; }
            }
            public sealed class Pistol : Entity<PistolId>;
            """);

        Assert.DoesNotContain(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
    }

    [Fact]
    public async Task Requests_rows_read_faces_and_a_childs_way_back_to_its_typed_root_are_not_RASK269()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + """
            public sealed record FuelingRequest(VehicleId Vehicle, VehicleId? Spare);
            public sealed class FuelingRow
            {
                public VehicleId VehicleId { get; set; }
            }
            public readonly partial record struct ConvoyId(int Value);
            public sealed class Convoy : Aggregate<ConvoyId>
            {
                public HasMany<Escort> Escorts { get; } = [];
            }
            public sealed class Escort : Entity<Guid>
            {
                public ConvoyId ConvoyId { get; private set; }
            }
            """);

        Assert.DoesNotContain(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
    }

    [Fact]
    public async Task An_aggregate_another_one_lists_is_no_child_of_it_so_its_id_is_RASK196()
    {
        var source = Fleet + """
            public sealed class Convoy : Aggregate<Guid>
            {
                public System.Collections.Generic.List<Escort> Escorts { get; } = [];
            }

            public sealed class Escort : Aggregate<Guid>
            {
                public Guid ConvoyId { get; private set; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), source);

        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("'Escort.ConvoyId'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("public Guid DepotId { get; private set; }")]
    [InlineData("public Guid ExternalId { get; private set; }")]
    [InlineData("public Guid DriverId { get; private set; }")]
    [InlineData("public int DriverId { get; private set; } public string Driver => \"\";")]
    public async Task The_tenant_an_id_naming_no_aggregate_another_key_type_and_a_taken_name_are_not_RASK196(string members)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + $$"""
            public sealed class Shift : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        Assert.DoesNotContain(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
    }

    [Fact]
    public async Task An_entity_with_a_form_is_RASK196_as_its_form_carries_a_References_as_its_id()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + """
            public sealed class Shift : Aggregate<Guid>
            {
                public int DriverId { get; private set; }
            }
            """);

        Assert.Contains(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length && d.Id == "RASK196");
    }

    [Theory]
    [InlineData("q.Where(f => f.Vehicle == other.Vehicle)")]
    [InlineData("q.Where(f => f.Vehicle != (References<Vehicle>?)other.Vehicle)")]
    public async Task A_query_comparing_two_references_is_RASK135(string query)
    {
        var source = Fleet + $$"""
            public static class Reads
            {
                public static object Load(IQueryable<Fueling> q, Fueling other) => {{query}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReferenceComparisonAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK135", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("compare the reference with the id", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RASK135_names_the_reference_first_when_the_other_side_is_converted_to_one()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static object Load(IQueryable<Fueling> q, Fueling other) => q.Where(f => (References<Vehicle>?)other.Vehicle == f.Vehicle);
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReferenceComparisonAnalyzer(), source);

        Assert.Contains("'f.Vehicle == vehicleId'", Assert.Single(diagnostics).GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("q.Where(f => f.Vehicle == null)")]
    [InlineData("q.Where(f => f.Vehicle != default)")]
    [InlineData("q.Where(f => f.Vehicle.HasValue)")]
    [InlineData("q.Where(f => q.Any(o => o.Vehicle == f.Vehicle))")]
    public async Task A_query_comparing_a_reference_with_nothing_or_another_row_s_or_two_references_outside_a_query_is_not_RASK135(string query)
    {
        var source = Fleet + $$"""
            public static class Reads
            {
                public static object Load(IQueryable<Fueling> q, Fueling other) => {{query}};
                public static bool Same(Fueling one, Fueling other) => one.Vehicle == other.Vehicle;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReferenceComparisonAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_relationship_Configure_names_settles_the_aggregate_whatever_the_id_is_called()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HeldReferenceAnalyzer(), Fleet + """
            public sealed class Shift : Aggregate<Guid>
            {
                public int? LeadDriverId { get; private set; }
                public int? TransactionTypeId { get; private set; }

                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Shift> b)
                {
                    b.HasOne<Driver>().WithMany().HasForeignKey(s => s.LeadDriverId);
                    b.HasOne<Driver>().WithMany().HasForeignKey(s => s.TransactionTypeId);
                }
            }
            """);

        var diagnostic = Assert.Single(diagnostics, static d => d.Location.SourceSpan.Start > Fleet.Length);
        Assert.Equal("LeadDriverId", diagnostic.Flagged());
    }
}
