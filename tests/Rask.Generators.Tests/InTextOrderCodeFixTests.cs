using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK200 quick-fix: the obsolete <c>InTextOrder()</c> comes out, and a bare <c>OrderBy</c> is left.</summary>
public class InTextOrderCodeFixTests
{
    private static readonly string[] References =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string query) => $$"""
        using System.Linq;
        using Rask.Data;
        namespace Fuel;
        public sealed class Driver
        {
            public string Name { get; set; } = "";
            public string City { get; set; } = "";
        }
        public static class Drivers
        {
            public static IQueryable<Driver> Sorted(IQueryable<Driver> drivers) => {{query}};
        }
        """;

    [Fact]
    public async Task The_RASK200_fix_leaves_the_text_InTextOrder_was_called_on()
    {
        var source = Source("drivers.OrderBy(d => d.Name.InTextOrder())");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new InTextOrderCodeFixProvider(), "RASK200", source, References);

        Assert.Contains("drivers.OrderBy(d => d.Name);", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("InTextOrder", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK200_fix_leaves_the_argument_of_a_static_call()
    {
        var source = Source("drivers.OrderBy(d => TextOrderExtensions.InTextOrder(d.Name))");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new InTextOrderCodeFixProvider(), "RASK200", source, References);

        Assert.Contains("drivers.OrderBy(d => d.Name);", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_takes_every_InTextOrder_of_the_document_out()
    {
        var source = Source("drivers.OrderBy(d => d.City.InTextOrder()).ThenByDescending(d => d.Name.InTextOrder())");

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAllAsync(new InTextOrderCodeFixProvider(), "RASK200", source, References);

        Assert.Contains("drivers.OrderBy(d => d.City).ThenByDescending(d => d.Name);", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("InTextOrder", fixedSource, StringComparison.Ordinal);
    }
}
