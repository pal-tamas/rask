namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A form model carries <c>public partial BelongsTo&lt;Vehicle&gt;? Vehicle { get; }</c> as the vehicle's key under the
///     reference's name — <c>VehicleId? Vehicle</c> — filled from the generated <c>VehicleId</c> and written back through it.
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

        public sealed partial class Fueling : Aggregate<Guid>, IHasForm
        {
            private Fueling() { }

            public decimal Litres { get; private set; }

            public partial BelongsTo<Vehicle> Vehicle { get; }

            public partial BelongsTo<Driver>? FilledBy { get; }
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
        Assert.DoesNotContain("BelongsTo<", model, StringComparison.Ordinal);
    }

    [Fact]
    public void ToModel_reads_the_generated_key_and_the_save_writes_it_back()
    {
        var run = Run();

        var model = run.GeneratedSource("Fleet.FuelingModel");

        Assert.Contains(
            "model.Vehicle = global::System.Collections.Generic.EqualityComparer<global::Fleet.VehicleId>.Default.Equals(entity.VehicleId, default!) ? null : entity.VehicleId;",
            model,
            StringComparison.Ordinal);
        Assert.Contains("model.FilledBy = entity.FilledById;", model, StringComparison.Ordinal);
        Assert.Contains("Name = \"set_VehicleId\")]", model, StringComparison.Ordinal);
        Assert.Contains("Name = \"set_FilledById\")]", model, StringComparison.Ordinal);
        Assert.Contains("_VehicleId(entity, __v", model, StringComparison.Ordinal);
        Assert.Contains("_FilledById(entity, null);", model, StringComparison.Ordinal);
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
