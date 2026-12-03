namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The traits an aggregate names are registered as one <c>TraitSet</c>, and an aggregate that names none registers
///     nothing.
/// </summary>
public class BroadcastConstGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, new ModelRegistryGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void An_aggregate_that_does_not_name_it_is_registered_without_it()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, IHasTimestamps, IVersioned, ISoftDeletes
            {
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());

        var conventions = run.GeneratedSource("__RaskConventions");
        Assert.Contains("Declare(typeof(global::Shop.Order), (global::Rask.Data.TraitSet)71)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_names_nothing_registers_nothing()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.False(run.HasGeneratedSource("__RaskConventions"));
    }
}
