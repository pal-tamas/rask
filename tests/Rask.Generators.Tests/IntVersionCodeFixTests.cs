using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>An int handed where an aggregate's RowVersion is taken (CS1503) is passed as a RowVersion.</summary>
public class IntVersionCodeFixTests
{
    private const string Source = """
        using System.Threading.Tasks;
        using Rask.Values;
        namespace Shop;
        public static class Supplies
        {
            public static Task Rename(int id, RowVersion version, string name) => Task.CompletedTask;
            public static Task Update(int id, string name, RowVersion? version = null) => Task.CompletedTask;
            public static Task Count(int id, int litres) => Task.CompletedTask;
        }
        public static class Page
        {
            public static async Task Run(int read)
            {
                await Supplies.Rename(1, 3, "a");
                await Supplies.Update(1, "b", version: read);
            }
        }
        """;

    [Fact]
    public async Task A_number_literal_given_as_the_version_is_wrapped_in_a_RowVersion()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixAsync(new IntVersionCodeFixProvider(), "CS1503", Source, "Rask.Wire");

        Assert.Contains("await Supplies.Rename(1, new global::Rask.Values.RowVersion(3), \"a\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_wraps_every_number_given_as_a_version_by_place_or_by_name()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixAllAsync(new IntVersionCodeFixProvider(), "CS1503", Source, "Rask.Wire");

        Assert.Contains("Supplies.Rename(1, new global::Rask.Values.RowVersion(3), \"a\")", fixed_, StringComparison.Ordinal);
        Assert.Contains("Supplies.Update(1, \"b\", version: new global::Rask.Values.RowVersion(read))", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_number_given_where_a_number_is_taken_gets_no_fix()
    {
        const string source = """
            using System.Threading.Tasks;
            namespace Shop;
            public static class Supplies
            {
                public static Task Count(int id, string litres) => Task.CompletedTask;
                public static Task Run() => Count(1, 5);
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new IntVersionCodeFixProvider(), "CS1503", source, "Rask.Wire");

        Assert.False(offered);
    }
}
