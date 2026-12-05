using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>RASK245: every member of a list's sort enum is given a column to order by.</summary>
public class SortColumnsAnalyzerTests
{
    private const string Rows = """
        using System;
        using System.Linq;
        using System.Linq.Expressions;
        namespace Demo;
        public enum DriverSort { Name, City, Since }
        public enum SortDirection { Ascending, Descending }
        public sealed record Driver(string Name, string City, DateOnly Since);
        public static class Rows
        {
            public static IQueryable<T> SortBy<T, TSort>(this IQueryable<T> rows, TSort sort, SortDirection direction,
                params (TSort Column, Expression<Func<T, object?>> Key)[] columns) where TSort : struct, Enum => rows;
        }
        """;

    [Fact]
    public async Task A_member_given_no_column_raises_RASK245()
    {
        var source = Rows + """

            public static class List
            {
                public static IQueryable<Driver> Of(IQueryable<Driver> rows, DriverSort sort, SortDirection dir) =>
                    rows.SortBy(sort, dir, (DriverSort.Name, d => d.Name), (DriverSort.City, d => d.City));
            }
            """;

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new SortColumnsAnalyzer(), source);

        var rask245 = Assert.Single(diagnostics, d => d.Id == "RASK245");
        Assert.Contains("DriverSort.Since", rask245.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("(DriverSort.Name, d => d.Name), (DriverSort.City, d => d.City), (DriverSort.Since, d => d.Since)")]
    [InlineData("Columns")]
    public async Task Every_member_given_or_an_array_it_cannot_read_raises_nothing(string columns)
    {
        var source = Rows + $$"""

            public static class List
            {
                private static readonly (DriverSort, Expression<Func<Driver, object?>>)[] Columns = [];
                public static IQueryable<Driver> Of(IQueryable<Driver> rows, DriverSort sort, SortDirection dir) =>
                    rows.SortBy(sort, dir, {{columns}});
            }
            """;

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new SortColumnsAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK245");
    }
}
