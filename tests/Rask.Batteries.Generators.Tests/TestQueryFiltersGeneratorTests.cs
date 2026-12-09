using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>Order.IgnoreQueryFilters()</c> is a test project's alone: the read faces' generator gives it only to a compilation
///     that references Rask.Testing.Data, so an app's own code has no way past its tenant and soft-delete filters but
///     <c>Order.Across("why")</c>.
/// </summary>
public class TestQueryFiltersGeneratorTests
{
    private const string App = """
        using System;
        using Rask.Data;
        namespace Shop;

        public sealed class Order : Aggregate<Guid>, ISoftDeletes
        {
            private Order() { }
            public string Number { get; private set; } = "";
        }

        public static class Reports
        {
            public static object Everything() => Order.IgnoreQueryFilters();
        }
        """;

    [Fact]
    public void An_app_without_Rask_Testing_Data_has_no_IgnoreQueryFilters()
    {
        var run = GeneratorHarness.Run(App, new ReadModelGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

        var errors = run.GeneratedCompileErrors();

        Assert.False(run.HasGeneratedSource("__RaskTestQueryFilters"));
        Assert.Contains(errors, e => e.Id == "CS0117" && e.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("IgnoreQueryFilters", StringComparison.Ordinal));
        Assert.DoesNotContain("IgnoreQueryFilters", run.GeneratedSource("Shop_OrderRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_query_of_the_app_has_no_IgnoreQueryFilters_to_chain()
    {
        var run = GeneratorHarness.Run(
            App.Replace("Order.IgnoreQueryFilters()", "Order.Where(o => o.Number != \"\").IgnoreQueryFilters()", StringComparison.Ordinal),
            new ReadModelGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

        var errors = run.GeneratedCompileErrors();

        Assert.Contains(errors, e => e.Id == "CS1061" && e.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("IgnoreQueryFilters", StringComparison.Ordinal));
    }
}
