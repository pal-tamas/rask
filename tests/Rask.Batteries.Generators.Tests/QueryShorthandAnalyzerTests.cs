using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The suggestions that write a read in the read face's own words: RASK299 one row by its id, RASK300 a navigation for
///     its id column, RASK301 a value object without its <c>.Value</c>.
/// </summary>
public class QueryShorthandAnalyzerTests
{
    [Theory]
    [InlineData("await Provider.Where(p => p.Id == id).First()", "Provider.Single(id)")]
    [InlineData("await Provider.Where(p => id == p.Id).SingleOrDefault(ct)", "Provider.SingleOrDefault(id, ct)")]
    [InlineData("(await Provider.Where(p => p.Id == id)).Single()", "await Provider.Single(id)")]
    [InlineData("(await Provider.Where(p => p.Id == id)).FirstOrDefault()?.Name", "(await Provider.SingleOrDefault(id))")]
    [InlineData("await Provider.FirstOrDefault(p => p.Id == id)", "Provider.SingleOrDefault(id)")]
    public async Task A_row_read_by_its_id_through_a_filter_is_RASK299(string read, string replacement)
    {
        var source = ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                public static async Task<object?> Load(ProviderId id, CancellationToken ct) => {{read}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadByIdAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK299", DiagnosticSeverity.Info), (diagnostic.Id, diagnostic.Severity));
        Assert.Equal(replacement, diagnostic.Properties["Replacement"]);
    }

    [Theory]
    [InlineData("await Provider.Where(p => p.Id == id && p.Name.Value == \"x\").First()")]
    [InlineData("await Provider.Where(p => p.Id == maybe).First()")]
    [InlineData("(await Provider.Where(p => p.Id == id)).Take(1).ToList()")]
    [InlineData("await Provider.Where(p => p.Id == p.Id).First()")]
    public async Task A_filter_that_is_more_than_the_id_or_an_id_of_another_type_is_not_RASK299(string read)
    {
        var source = ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                public static async Task<object?> Load(ProviderId id, ProviderId? maybe) => {{read}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadByIdAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("t => t.ProviderId == id", "t.Provider")]
    [InlineData("t => id != t.ProviderId", "t.Provider")]
    public async Task A_query_comparing_an_id_column_its_navigation_compares_is_RASK300(string predicate, string replacement)
    {
        var source = ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                public static ModelQuery<TransactionRead> Load(ProviderId id) => Transaction.Where({{predicate}});
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadReferenceIdAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK300", "t.ProviderId", replacement), (diagnostic.Id, diagnostic.Flagged(), diagnostic.Properties["Replacement"]));
    }

    [Fact]
    public async Task An_id_column_compared_outside_a_query_or_with_nothing_is_not_RASK300()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static bool Same(TransactionRead t, ProviderId id) => t.ProviderId == id;
                public static ModelQuery<TransactionRead> Load() => Transaction.Where(t => t.ProviderId == default(ProviderId?));
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadReferenceIdAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("t => t.Provider == default", "default", "t.Provider == null")]
    [InlineData("t => default(ProviderId) != t.Provider", "default(ProviderId)", "null != t.Provider")]
    public async Task A_navigation_compared_with_the_default_id_is_the_RASK308_error(string predicate, string flagged, string meant)
    {
        var source = ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                public static ModelQuery<TransactionRead> Load() => Transaction.Where({{predicate}});
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadReferenceIdAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK308", DiagnosticSeverity.Error, flagged), (diagnostic.Id, diagnostic.Severity, diagnostic.Flagged()));
        Assert.Contains(meant, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_navigation_compared_with_null_is_not_RASK308()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static ModelQuery<TransactionRead> Load() => Transaction.Where(t => t.Provider == null);
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ReadReferenceIdAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("Provider.Where(p => p.Name.Value.Contains(typed))", "p.Name.Value.Contains(typed)", "p.Name.Contains(typed)")]
    [InlineData("Provider.Where(p => p.Name.Value.StartsWith(typed))", "p.Name.Value.StartsWith(typed)", "p.Name.StartsWith(typed)")]
    [InlineData("Provider.Where(p => p.Name.Value.EndsWith(typed))", "p.Name.Value.EndsWith(typed)", "p.Name.EndsWith(typed)")]
    [InlineData("Provider.Where(p => true).OrderBy(p => p.Name.Value)", "p.Name.Value", "p.Name")]
    [InlineData("Provider.Where(p => true).OrderByDescending(p => p.Name.Value)", "p.Name.Value", "p.Name")]
    public async Task A_query_reading_a_value_objects_Value_it_says_itself_is_RASK301(string query, string flagged, string replacement)
    {
        var source = ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                public static ModelQuery<ProviderRead> Load(string typed) => {{query}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValueInQueryAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK301", flagged, replacement), (diagnostic.Id, diagnostic.Flagged(), diagnostic.Properties["Replacement"]));
    }

    [Fact]
    public async Task A_Value_read_in_memory_or_searched_for_a_character_is_not_RASK301()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static bool Has(ProviderRead p, string typed) => p.Name.Value.Contains(typed);
                public static ModelQuery<ProviderRead> Load() => Provider.Where(p => p.Name.Value.Contains('x'));
                public static object Sorted(ProviderRead[] rows) => rows.OrderBy(p => p.Name.Value).ToList();
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValueInQueryAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
