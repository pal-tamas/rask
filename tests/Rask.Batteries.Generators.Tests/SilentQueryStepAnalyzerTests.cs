using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK395: a step EF Core hands back unread on a query that is not its own.</summary>
public sealed class SilentQueryStepAnalyzerTests
{
    [Theory]
    [InlineData("rows.Include(t => t.Provider)", "Include", "before AsQueryable()")]
    [InlineData("rows.Where(t => t.Id != default).OrderBy(t => t.Id).AsSplitQuery()", "AsSplitQuery", "before AsQueryable()")]
    [InlineData("rows.Include(t => t.Provider).ThenInclude(p => p.Name)", "Include", "before AsQueryable()")] // said once
    [InlineData("rows.IgnoreQueryFilters()", "IgnoreQueryFilters", "Across(")]
    [InlineData("rows.TagWith(\"list\")", "TagWith", "leave it out")]
    public async Task A_step_that_does_nothing_is_named_with_what_to_write(string query, string step, string instead)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SilentQueryStepAnalyzer(), Source(query));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(("RASK395", DiagnosticSeverity.Warning), (diagnostic.Id, diagnostic.Severity));
        var message = diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"'{step}'", message, StringComparison.Ordinal);
        Assert.Contains(instead, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rows.Where(t => t.Id != default).AsNoTracking()")] // nothing is tracked, as it asks
    [InlineData("db.Set<TransactionRead>().Where(t => t.Id != default).Include(t => t.Provider).AsSplitQuery()")] // EF Core's own query
    [InlineData("db.Set<Plain>().Include(p => p.Next).Select(p => p.Row)")]
    public async Task A_step_that_does_what_it_says_is_not(string query)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SilentQueryStepAnalyzer(), Source(query));

        Assert.Empty(diagnostics);
    }

    private static string Source(string query) =>
        ReadShorthandSources.Fleet.Replace("using Rask.Data;", "using Microsoft.EntityFrameworkCore;\n        using Rask.Data;", StringComparison.Ordinal) + $$"""
            public sealed class Plain { public Plain? Next { get; set; } public TransactionRead Row { get; set; } = null!; }

            public static class Reads
            {
                public static IQueryable<TransactionRead> Load(IQueryable<TransactionRead> rows, DbContext db) => {{query}};
            }
            """;
}
