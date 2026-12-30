using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.ReadFaces;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     What a list page reads, as SQL each database writes: a page ordered then by the row's typed key, a direction, a
///     lookup of two columns, and the totals of a value object's number.
/// </summary>
/// <remarks>Proved without a server: a model and a query's SQL need a provider but no connection.</remarks>
public sealed class ListQuerySqlTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    public static TheoryData<string> Providers => ["SqlServer", "Postgres", "Sqlite"];

    [Theory]
    [MemberData(nameof(Providers))]
    public void A_page_is_ordered_then_by_the_typed_key_and_windowed(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var flatbeds = read.Set<HouseboatRead>();

        var tied = Flat(RowPaging.Stable(flatbeds.OrderBy(t => t.Axles).Where(t => t.Axles.Value > 2)).Skip(20).Take(10).ToQueryString());
        var keyed = Flat(RowPaging.Stable(flatbeds.OrderByDescending(t => t.Id)).Skip(20).Take(10).ToQueryString());
        var unordered = Flat(RowPaging.Stable(flatbeds.Where(t => t.Axles.Value > 2)).Take(10).ToQueryString());

        Assert.True(Regex.IsMatch(tied, Ordered("axles", "id")), tied);
        Assert.True(Regex.IsMatch(keyed, Ordered("id DESC")), keyed);
        Assert.True(Regex.IsMatch(unordered, Ordered("id")), unordered);
        Assert.Matches(provider == "SqlServer" ? "OFFSET .* ROWS FETCH NEXT .* ROWS ONLY" : "LIMIT .* OFFSET", tied);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void A_direction_orders_the_sql_that_way(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var flatbeds = read.Set<HouseboatRead>();

        var sql = Flat(flatbeds.OrderByDescending(t => t.Plate).ThenBy(t => t.Axles).ToQueryString());

        Assert.Matches(Ordered("plate DESC", "axles"), sql);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void A_lookup_selects_its_two_columns_alone(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var pair = ModelQuery<HouseboatRead>.Pair(t => t.Id, t => t.Plate);

        var sql = Flat(read.Set<HouseboatRead>().Select(pair).ToQueryString());

        Assert.Matches(@"^SELECT \W?f\W?\.\W?id\W?, \W?f\W?\.\W?plate\W? FROM", sql);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void The_totals_of_a_value_objects_number_are_sql(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var flatbeds = read.Set<HouseboatRead>();

        var sql = Flat(flatbeds.GroupBy(_ => 1).Select(g => new
        {
            Sum = g.Sum(t => (decimal?)t.Yard!.Value),
            Mean = g.Average(t => (decimal?)t.Yard!.Value),
            Least = g.Min(t => (long?)t.Axles.Value),
            Latest = g.Max(t => (DateOnly?)t.Inspected!.Value),
        }).ToQueryString());

        Assert.Matches(@"(?i)sum\(.*avg\(.*min\(.*max\(", sql);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void A_text_searched_by_itself_is_its_columns_search(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var flatbeds = read.Set<HouseboatRead>();

        var bare = Flat(flatbeds.Where(t => t.Plate.Contains("AB")).ToQueryString());
        var valued = Flat(flatbeds.Where(t => t.Plate.Value.Contains("AB")).ToQueryString());

        Assert.Equal(valued, bare);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void A_navigation_compared_with_an_id_is_its_key_column_without_a_join(string provider)
    {
        using var bound = Db.Use(() => Write(provider));
        using var read = Read(provider);
        var trips = read.Set<HouseboatTripRead>();
        var id = new HouseboatId(7);

        var navigation = Flat(trips.Where(t => t.Houseboat == id).ToQueryString());
        var column = Flat(trips.Where(t => t.HouseboatId == id).ToQueryString());

        Assert.Equal(column, navigation);
        Assert.DoesNotContain("JOIN", navigation, StringComparison.OrdinalIgnoreCase);
    }

    // `ORDER BY [f].[axles], [f].[id]` in any database's quoting: the columns named, in order, and nothing after them. A
    // text column may carry the app culture's collation (SQL Server's `[f].[plate] COLLATE Hungarian_100_CI_AS_SC DESC`).
    private static string Ordered(params string[] columns) =>
        "ORDER BY " + string.Join(", ", columns.Select(static c => @"\W?f\W?\.\W?" + (c.Contains(' ', StringComparison.Ordinal)
            ? c.Replace(" ", @"\W?( COLLATE \S+)? ", StringComparison.Ordinal)
            : c + @"\W?( COLLATE \S+)?")))
        + "( LIMIT| OFFSET|$)";

    // The SQL on one line, its parameter declarations left out.
    private static string Flat(string sql) =>
        Regex.Replace(Regex.Replace(sql, @"^(\.param|DECLARE|SET|-- ).*$", "", RegexOptions.Multiline), @"\s+", " ").Trim();

    private static ReadFaceAppContext Write(string provider) =>
        new(provider switch
        {
            "SqlServer" => new DbContextOptionsBuilder<ReadFaceAppContext>().UseRaskSqlServerAt(OfflineSqlServer).Options,
            "Postgres" => new DbContextOptionsBuilder<ReadFaceAppContext>().UseRaskPostgresAt(OfflinePostgres).Options,
            _ => new DbContextOptionsBuilder<ReadFaceAppContext>().UseRaskSqliteAt("Data Source=:memory:").Options,
        });

    private static RaskReadDbContext Read(string provider) =>
        new(provider switch
        {
            "SqlServer" => new DbContextOptionsBuilder<RaskReadDbContext>().UseRaskSqlServerAt(OfflineSqlServer).Options,
            "Postgres" => new DbContextOptionsBuilder<RaskReadDbContext>().UseRaskPostgresAt(OfflinePostgres).Options,
            _ => new DbContextOptionsBuilder<RaskReadDbContext>().UseRaskSqliteAt("Data Source=:memory:").Options,
        });
}
