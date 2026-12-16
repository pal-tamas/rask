using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public References&lt;Vehicle&gt;? Vehicle { get; private set; }</c>: its registration, the typed <c>Id</c> and the
///     typed id's conversion, the read face's column and navigation, and the declarations that cannot be mapped (RASK194).
/// </summary>
public class ReferencesGeneratorTests
{
    private const string Fleet = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        namespace Fleet;

        public readonly partial record struct VehicleId(int Value);

        public sealed class Owner : Aggregate<Guid>
        {
            public string Name { get; private set; } = "";
        }

        public sealed class Vehicle : Aggregate<VehicleId>
        {
            public string Plate { get; private set; } = "";
            public Guid OwnerId { get; private set; }
        }

        public sealed class Driver : Aggregate<int>
        {
            public string Name { get; private set; } = "";
        }
        """;

    private const string Fueling = Fleet + """
        public sealed class Fueling : Aggregate<Guid>
        {
            public decimal Litres { get; private set; }

            public References<Vehicle>? Vehicle { get; private set; }

            public References<Driver> FilledBy { get; private set; }

            public void Fill(VehicleId vehicle, Driver driver)
            {
                Vehicle = vehicle;
                FilledBy = driver;
            }

            public void Move(VehicleId? vehicle) => Vehicle = vehicle;

            public void Clear() => Vehicle = null;

            public bool Took(VehicleId vehicle) => Vehicle == vehicle && Vehicle?.Id == vehicle && FilledBy.Id > 0;
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new ReferencesGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask194(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK194").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_reference_is_set_from_its_typed_id_an_aggregate_or_null_and_compiles_with_nothing_added_to_the_entity()
    {
        var run = Run(Fueling);

        var registration = run.GeneratedSource("Fleet.Fueling.References");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask194(run));
        Assert.DoesNotContain("partial class Fueling", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_reference_is_registered_with_its_column_type_when_the_assembly_loads()
    {
        var generated = Run(Fueling).GeneratedSource("Fleet.Fueling.References").ReplaceLineEndings("\n");

        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", generated, StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareReferences<global::Fleet.Fueling, global::Fleet.Vehicle, global::Fleet.VehicleId?>(\n            \"Vehicle\", true,",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareReferences<global::Fleet.Fueling, global::Fleet.Driver, int>(\n            \"FilledBy\", false,",
            generated,
            StringComparison.Ordinal);
        Assert.Contains("Name = \"set_Vehicle\")]", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_aggregate_referred_to_gets_a_typed_Id_and_its_typed_id_the_conversion_and_comparison()
    {
        var generated = Run(Fueling).GeneratedSource("Fleet.Vehicle.References");

        Assert.Contains("namespace Rask.Data", generated, StringComparison.Ordinal);
        Assert.Contains("static class Fleet_VehicleReferences", generated, StringComparison.Ordinal);
        Assert.Contains("extension(global::Rask.Data.References<global::Fleet.Vehicle> reference)", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.VehicleId Id => (global::Fleet.VehicleId)reference.Key!;", generated, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.VehicleId Id => (global::Fleet.VehicleId)reference!.Value.Key!;", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool Contains(this global::System.Linq.IQueryable<global::Fleet.VehicleId> ids, global::Rask.Data.References<global::Fleet.Vehicle>? reference)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool Contains(this global::System.Collections.Generic.IEnumerable<global::Fleet.VehicleId> ids, global::Rask.Data.References<global::Fleet.Vehicle> reference)", generated, StringComparison.Ordinal);
        Assert.Contains("public static implicit operator global::Rask.Data.References<global::Fleet.Vehicle>(VehicleId id)", generated, StringComparison.Ordinal);
        Assert.Contains("public static explicit operator VehicleId(global::Rask.Data.References<global::Fleet.Vehicle> reference)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool operator ==(global::Rask.Data.References<global::Fleet.Vehicle>? reference, VehicleId? id)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool operator ==(global::Rask.Data.References<global::Fleet.Vehicle> reference, VehicleId id)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool operator ==(VehicleId? id, global::Rask.Data.References<global::Fleet.Vehicle>? reference)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool operator !=(VehicleId id, global::Rask.Data.References<global::Fleet.Vehicle> reference)", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_keyed_by_a_plain_type_gets_its_typed_Id_and_no_conversion()
    {
        var generated = Run(Fueling).GeneratedSource("Fleet.Driver.References");

        Assert.Contains("public int Id => (int)reference.Key!;", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("implicit operator", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_nothing_refers_to_gets_nothing()
    {
        var run = Run(Fueling);

        var referred = run.HasGeneratedSource("Fleet.Owner.References");

        Assert.False(referred);
    }

    [Fact]
    public void Another_aggregates_id_does_not_convert_to_a_reference()
    {
        var run = Run(Fleet + """
            public readonly partial record struct PumpId(int Value);
            public sealed class Pump : Aggregate<PumpId>;
            public sealed class Fueling : Aggregate<Guid>
            {
                public References<Vehicle>? Vehicle { get; private set; }
                public References<Pump>? Pump { get; private set; }
                public void Fill(PumpId pump) => Vehicle = pump;
            }
            """);

        var errors = run.GeneratedCompileErrors().Select(static d => d.Id);

        Assert.Contains("CS0029", errors);
    }

    [Fact]
    public void The_read_face_has_the_id_and_a_navigation_named_by_the_declaration_with_no_RASK089()
    {
        var run = Run(Fueling);

        var face = run.GeneratedSource("Fleet_FuelingRead");

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK089" or "RASK112");
        Assert.Contains("public global::Fleet.VehicleId? VehicleId { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.VehicleRead? Vehicle { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public int FilledById { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.DriverRead FilledBy { get; init; } = null!;", face, StringComparison.Ordinal);
    }

    [Fact]
    public void The_aggregate_referred_to_reads_back_the_rows_that_point_at_it()
    {
        var face = Run(Fueling).GeneratedSource("Fleet_VehicleRead");

        Assert.Contains("global::System.Collections.Generic.IReadOnlyList<global::Fleet.FuelingRead> Fuelings", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_reads_nothing_itself()
    {
        var face = Run(Fueling).GeneratedSource("Fleet_VehicleRead");

        Assert.DoesNotContain("References", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_relationship_Configure_says_through_Reference_is_the_one_navigation_named_by_the_declaration()
    {
        var run = Run(Fleet + """
            public sealed class Fueling : Aggregate<Guid>
            {
                public References<Vehicle>? Vehicle { get; private set; }

                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Fueling> b) =>
                    b.Reference(f => f.Vehicle).OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict);
            }
            """);

        var face = run.GeneratedSource("Fleet_FuelingRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK089" or "RASK112");
        Assert.Equal(2, face.Split("VehicleRead? Vehicle { get; init; }").Length);
    }

    [Fact]
    public void A_reference_on_a_child_names_another_aggregate_like_one_on_its_root()
    {
        var run = Run(Fleet + """
            public sealed class Trip : Aggregate<Guid>
            {
                public HasMany<Leg> Legs { get; } = [];
            }

            public sealed class Leg : Entity<Guid>
            {
                public References<Vehicle> Vehicle { get; private set; }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask194(run));
        Assert.Contains("DeclareReferences<global::Fleet.Leg, global::Fleet.Vehicle, global::Fleet.VehicleId>", run.GeneratedSource("Fleet.Leg.References"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_get_only_reference_is_mapped_and_written_back_through_its_backing_field()
    {
        var run = Run(Fleet + """
            public sealed class Fueling : Aggregate<Guid>
            {
                private Fueling() { }
                public Fueling(VehicleId vehicle) { Id = Guid.NewGuid(); Vehicle = vehicle; }
                public References<Vehicle> Vehicle { get; }
            }
            """);

        var generated = run.GeneratedSource("Fleet.Fueling.References");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask194(run));
        Assert.Contains("UnsafeAccessorKind.Field, Name = \"<Vehicle>k__BackingField\")]", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("set_Vehicle", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public partial References<Vehicle>? Vehicle { get; }", "it is partial, and a reference is a plain property: declare 'public References<Vehicle>? Vehicle { get; private set; }'")]
    [InlineData("public References<Vehicle>? Vehicle { get { return default; } }", "it has no setter and no field of its own")]
    [InlineData("public References<Vehicle>? Vehicle { get; init; }", "it has no setter and no field of its own")]
    [InlineData("public References<Vehicle>? Vehicle { get; private set; } public int? VehicleId { get; private set; }", "'Fueling' already has a 'VehicleId'")]
    public void A_declaration_Rask_cannot_map_is_RASK194(string members, string reason)
    {
        var run = Run(Fleet + $$"""
            public sealed partial class Fueling : Aggregate<Guid>
            {
                {{members}}
            }
            """);

        var message = Assert.Single(Rask194(run));
        Assert.StartsWith("'Fueling.Vehicle' cannot be a References: ", message, StringComparison.Ordinal);
        Assert.Contains(reason, message, StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Fleet.Fueling.References"));
    }

    [Theory]
    [InlineData("public sealed class Fueling", "References<Vehicle>", "'Fueling' is no entity")]
    [InlineData("public sealed class Fueling<T> : Aggregate<Guid>", "References<Vehicle>", "'Fueling' is generic")]
    [InlineData("public sealed class Fueling : Aggregate<Guid>", "References<Depot>", "'Depot' is the tenant, which IBelongsTo<Depot> keeps")]
    public void A_reference_its_type_or_target_cannot_carry_is_RASK194(string declaration, string type, string reason)
    {
        var run = Run(Fleet + $$"""
            public sealed class Depot : Aggregate<Guid>, ITenant;
            public sealed class Pump : Aggregate<Guid>
            {
                public HasMany<Nozzle> Nozzles { get; } = [];
            }
            public sealed class Nozzle : Entity<Guid>;
            {{declaration}}
            {
                public {{type}}? Vehicle { get; private set; }
            }
            """);

        Assert.Contains(Rask194(run), message => message.Contains(reason, StringComparison.Ordinal));
    }

    [Fact]
    public void A_reference_to_a_child_of_another_aggregate_is_mapped_with_its_typed_Id_conversion_and_read_navigation()
    {
        var run = Run(Fleet + """
            public readonly partial record struct GasRefundId(Guid Value);

            public sealed class GasRefundCase : Aggregate<Guid>
            {
                public HasMany<GasRefund> Refunds { get; } = [];
            }

            public sealed class GasRefund : Entity<GasRefundId>
            {
                public decimal Litres { get; private set; }
            }

            public sealed class Transaction : Aggregate<Guid>
            {
                public References<GasRefund>? HeldBy { get; private set; }

                public void HoldFor(GasRefundId refund) => HeldBy = refund;

                public bool HeldFor(GasRefundId refund) => HeldBy == refund && HeldBy?.Id == refund;
            }
            """);

        var registration = run.GeneratedSource("Fleet.Transaction.References");
        var references = run.GeneratedSource("Fleet.GasRefund.References");
        var face = run.GeneratedSource("Fleet_TransactionRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask194(run));
        Assert.Contains("DeclareReferences<global::Fleet.Transaction, global::Fleet.GasRefund, global::Fleet.GasRefundId?>", registration, StringComparison.Ordinal);
        Assert.Contains("public static implicit operator global::Rask.Data.References<global::Fleet.GasRefund>(GasRefundId id)", references, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.GasRefundId? HeldById { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.GasRefundRead? HeldBy { get; init; }", face, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_referring_to_a_child_it_holds_itself_is_RASK194()
    {
        var run = Run(Fleet + """
            public sealed class Trip : Aggregate<Guid>
            {
                public HasMany<Leg> Legs { get; } = [];

                public References<Leg>? Current { get; private set; }
            }

            public sealed class Leg : Entity<Guid>;
            """);

        Assert.Contains(Rask194(run), static m => m.Contains("'Leg' is a child of 'Trip' itself, which holds it already", StringComparison.Ordinal));
    }

    [Fact]
    public void A_child_referring_to_the_root_that_holds_it_is_RASK194()
    {
        var run = Run(Fleet + """
            public sealed class Trip : Aggregate<Guid>
            {
                public HasMany<Leg> Legs { get; } = [];
            }

            public sealed class Leg : Entity<Guid>
            {
                public References<Trip> Trip { get; private set; }
            }
            """);

        Assert.Contains(Rask194(run), static m => m.Contains("'Leg' is a child of 'Trip', which reaches it already", StringComparison.Ordinal));
    }

    [Fact]
    public void The_RASK194_descriptor_is_an_error_with_its_help_link()
    {
        var descriptor = ReferencesGenerator.Rask194;

        Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
        Assert.EndsWith("#rask194", descriptor.HelpLinkUri, StringComparison.Ordinal);
    }
}
