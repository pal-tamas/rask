namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>SupplyCreated</c>, <c>SupplyUpdated</c> and <c>SupplyDeleted</c> beside every aggregate <c>Supply</c>: generated,
///     except a name the app already declares, which it keeps — said as RASK202, since no save raises that one.
/// </summary>
public class LifecycleEventGeneratorTests
{
    private const string Supplies = """
        using System;
        using Rask.Data;
        namespace Stock;

        public sealed class Supply : Aggregate<Guid>
        {
            public decimal Litres { get; private set; }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new LifecycleEventGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    [Fact]
    public void An_aggregate_gets_its_three_lifecycle_events_and_they_compile()
    {
        var run = Run(Supplies);

        var events = run.GeneratedSource("Stock.Supply.Lifecycle");
        Assert.Contains("record SupplyCreated", events, StringComparison.Ordinal);
        Assert.Contains("record SupplyUpdated", events, StringComparison.Ordinal);
        Assert.Contains("record SupplyDeleted", events, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK202");
    }

    [Fact]
    public void A_type_the_app_names_like_one_keeps_the_name_and_is_RASK202()
    {
        var run = Run(Supplies + """

            public sealed record SupplyDeleted(Guid Id, string Why);
            """);

        var events = run.GeneratedSource("Stock.Supply.Lifecycle");
        var said = Assert.Single(run.Diagnostics, static d => d.Id == "RASK202");
        Assert.DoesNotContain("record SupplyDeleted", events, StringComparison.Ordinal);
        Assert.Contains("record SupplyCreated", events, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("'SupplyDeleted' is declared here", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
