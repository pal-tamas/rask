namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     An aggregate holding <c>public References&lt;Vehicle&gt;? Vehicle { get; private set; }</c> beside the generated writes.
/// </summary>
public class ReferencesFormModelTests
{
    private const string Source = """
        using System;
        using System.ComponentModel.DataAnnotations;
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

        public sealed class Fueling : Aggregate<Guid>
        {
            private Fueling() { }

            public decimal Litres { get; private set; }

            [Display(Name = "Jármű")]
            public References<Vehicle> Vehicle { get; private set; }

            public References<Driver>? FilledBy { get; private set; }
        }
        """;

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(
            Source,
            [new ReferencesGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_reference_on_an_aggregate_with_generated_writes_is_no_RASK194()
    {
        var run = Run();

        var refused = run.Diagnostics.Where(static d => d.Id == "RASK194");

        Assert.Empty(refused);
        Assert.True(run.HasGeneratedSource("Fleet.Fueling.References"));
    }

    [Fact]
    public void A_references_key_column_on_the_read_face_carries_the_references_Display()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_FuelingRead.g.cs").ReplaceLineEndings("\n");

        Assert.Matches(@"DisplayAttribute\(Name = ""Jármű""\)\]\n\s+public [\w:.]*VehicleId VehicleId \{ get; init; \}", face);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(face, "Jármű"));
    }
}
