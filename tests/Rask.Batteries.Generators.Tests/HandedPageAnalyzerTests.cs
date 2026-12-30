using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK389: a page's query hands its page number to a method of another class, where no rule of Rask's can see it page anything.</summary>
public class HandedPageAnalyzerTests
{
    private const string Attribute = """

        namespace Rask.Core.Routing
        {
            public sealed class QueryParamAttribute : System.Attribute { }
        }

        """;

    private static async Task<IEnumerable<string>> Flagged(string query, string page = "public int Page { get; set; } = 1;")
    {
        var found = await ModelStateAnalyzerHarness.RunAsync(new HandedPageAnalyzer(), QueryStubs.Core + Attribute + $$"""
            namespace Fleet
            {
                using System.Collections.Generic;
                using System.Linq;
                using Rask.Core;
                using Rask.Core.Routing;

                public sealed class Rows
                {
                    public List<string> Read(string? depot, int page) => new();
                    public List<string> All(string? depot) => new();
                }

                public sealed class RowsPage(Rows rows) : Component
                {
                    [QueryParam] public string? Depot { get; set; }

                    [QueryParam] {{page}}

                    public int Size { get; set; } = 1;

                    private Query<List<string>> Shown => Query(() => {{query}});

                    private List<string> Own(string? depot, int page) => rows.All(depot).Skip((page - 1) * 20).ToList();
                }
            }
            """);

        return found.Where(static d => d.Id == "RASK389").Select(static d => d.Flagged());
    }

    [Theory]
    [InlineData("rows.Read(Depot, Page)", "Page")]
    [InlineData("rows.Read(null, Page).Where(row => row == Depot).ToList()", "Page")]
    public async Task A_page_number_handed_on_beside_a_filter_is_reported(string query, string flagged)
    {
        var reported = await Flagged(query);

        Assert.Equal([flagged], reported);
    }

    [Theory]
    [InlineData("rows.All(Depot).Skip((Page - 1) * 20).ToList()")] // paged here
    [InlineData("rows.Read(null, Page)")] // nothing else it is read under
    [InlineData("rows.Read(Depot, 3)")]
    [InlineData("rows.Read(Depot, Size)")] // no member of the address
    [InlineData("Own(Depot, Page)")] // the page's own method is read through
    public async Task A_query_that_pages_itself_or_has_no_filter_is_not(string query)
    {
        var reported = await Flagged(query);

        Assert.Empty(reported);
    }

    [Fact]
    public async Task A_number_that_does_not_start_at_one_is_no_page()
    {
        var reported = await Flagged("rows.Read(Depot, Year)", "public int Year { get; set; } = 2026;");

        Assert.Empty(reported);
    }
}
