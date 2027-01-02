namespace Rask.Data.Tests;

/// <summary>
///     The read guard's exemption for a query that reads nothing by construction: only a SELECT whose outermost WHERE is
///     the false literal a provider folds a predicate to — never a false part of a larger read.
/// </summary>
public sealed class ReadsNothingTests
{
    [Theory]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE 0")]
    [InlineData("SELECT [s].[name] FROM [saves] AS [s] WHERE 0 = 1")]
    [InlineData("SELECT s.name FROM rask.saves AS s WHERE FALSE")]
    [InlineData("SELECT [s].[name] FROM [saves] AS [s] WHERE 0 = 1 ORDER BY [s].[id] OFFSET @p ROWS FETCH NEXT @q ROWS ONLY")]
    [InlineData("SELECT \"s\".\"id\" FROM \"saves\" AS \"s\" LEFT JOIN (SELECT \"d\".\"id\" FROM \"drawers\" AS \"d\" WHERE \"d\".\"tenant_id\" = @t) AS \"x\" ON \"s\".\"id\" = \"x\".\"id\" WHERE 0 ORDER BY \"s\".\"id\"")]
    [InlineData("SELECT COUNT(*) FROM [saves] AS [s] WHERE (0 = 1)")]
    public void A_select_whose_outermost_where_is_false_reads_nothing(string sql)
    {
        var nothing = ReadsNothing.Is(sql);

        Assert.True(nothing);
    }

    [Theory]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\"")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE \"s\".\"name\" IN (SELECT \"x\".\"n\" FROM \"x\" AS \"x\" WHERE 0)")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE 0 OR \"s\".\"name\" <> ''")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE 0 UNION ALL SELECT \"t\".\"name\" FROM \"saves\" AS \"t\"")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE 0; SELECT \"t\".\"name\" FROM \"saves\" AS \"t\"")]
    [InlineData("SELECT \"s\".\"name\" FROM (SELECT * FROM \"saves\" AS \"x\" WHERE 0) AS \"s\"")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE \"s\".\"name\" = 'WHERE 0'")]
    [InlineData("SELECT \"s\".\"name\" FROM \"saves\" AS \"s\" WHERE 0 = 0")]
    public void A_read_with_no_false_outermost_where_or_more_beside_it_is_not_exempt(string sql)
    {
        var nothing = ReadsNothing.Is(sql);

        Assert.False(nothing);
    }
}
