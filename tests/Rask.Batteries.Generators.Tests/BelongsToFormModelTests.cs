namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A form model carries <c>public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }</c> as the vehicle's key under
///     the reference's name — <c>VehicleId? Vehicle</c> — read off the reference and written back as the reference it makes.
/// </summary>
public class BelongsToFormModelTests
{
    private const string Source = """
        using System;
        using Rask.Data;
        namespace Fleet;

        public readonly partial record struct VehicleId(int Value);

        public sealed class Vehicle : Aggregate<VehicleId>
        {
            public string Plate { get; private set; } = "";
        }

        public sealed class Driver : Aggregate<int>
        {
            public string Name { get; private set; } = "";
        }

        public sealed class Fueling : Aggregate<Guid>, IHasForm
        {
            private Fueling() { }

            public decimal Litres { get; private set; }

            public BelongsTo<Vehicle> Vehicle { get; private set; }

            public BelongsTo<Driver>? FilledBy { get; private set; }
        }
        """;

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(
            Source,
            [new BelongsToGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_reference_is_the_key_of_the_row_it_names_under_its_own_name()
    {
        var run = Run();

        var model = run.GeneratedSource("Fleet.FuelingModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Fleet.VehicleId? Vehicle { get; set; }", model, StringComparison.Ordinal);
        Assert.Contains("public int? FilledBy { get; set; }", model, StringComparison.Ordinal);
        Assert.DoesNotContain("VehicleId { get; set; }", model, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsTo<global::Fleet.Vehicle>? Vehicle", model, StringComparison.Ordinal);
    }

    [Fact]
    public void ToModel_reads_the_id_off_the_reference_and_the_save_writes_back_the_reference_it_makes()
    {
        var run = Run();

        var model = run.GeneratedSource("Fleet.FuelingModel");

        Assert.Contains("model.Vehicle = (global::Fleet.VehicleId?)entity.Vehicle.Key;", model, StringComparison.Ordinal);
        Assert.Contains("model.FilledBy = (int?)entity.FilledBy?.Key;", model, StringComparison.Ordinal);
        Assert.Contains("Name = \"set_Vehicle\")]", model, StringComparison.Ordinal);
        Assert.Contains("Name = \"set_FilledBy\")]", model, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.BelongsTo.FromKey<global::Fleet.Vehicle>(__v", model, StringComparison.Ordinal);
        Assert.Contains("_FilledBy(entity, null);", model, StringComparison.Ordinal);
    }

    [Fact]
    public void A_required_reference_is_required_and_either_is_another_rows_id()
    {
        var run = Run();

        var model = run.GeneratedSource("Fleet.FuelingModel");

        Assert.Contains("property is \"Litres\" or \"Vehicle\";", model, StringComparison.Ordinal);
        Assert.Contains("\"Vehicle\" => new global::Rask.Core.Forms.FieldShape(global::Rask.Core.Forms.FieldKind.Id),", model, StringComparison.Ordinal);
        Assert.Contains("\"FilledBy\" => new global::Rask.Core.Forms.FieldShape(global::Rask.Core.Forms.FieldKind.Id),", model, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_on_an_aggregate_with_a_form_is_no_RASK194()
    {
        var run = Run();

        var refused = run.Diagnostics.Where(static d => d.Id == "RASK194");

        Assert.Empty(refused);
        Assert.True(run.HasGeneratedSource("Fleet.Fueling.BelongsTo"));
    }
}
