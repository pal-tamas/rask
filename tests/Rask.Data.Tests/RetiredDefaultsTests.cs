using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Providers.E2E.Tests;

namespace Rask.Data.Tests;

/// <summary>
///     What a column that leaves the model starts at in the rows the new release adds, in each provider's own words, offline:
///     a value the release before can read, or none where any would be wrong. The provider suite runs the same two releases.
/// </summary>
public sealed class RetiredDefaultsTests : IDisposable
{
    private const string NoGuid = "'00000000-0000-0000-0000-000000000000'";

    public void Dispose() => RetiredColumns.SnapshotInFlow.Value = null;

    [Fact]
    public void On_sqlite_each_required_column_starts_at_what_the_release_before_reads() =>
        Assert.Equal(
            ("''", "strftime('%Y-%m-%d %H:%M:%f', 'now')", "strftime('%Y-%m-%d %H:%M:%f', 'now')", "date('now')", "0", NoGuid, "'[]'", "'[]'", "'Sea'", "5"),
            Defaults(static o => o.UseSqlite("Data Source=:memory:"), static o => o.UseSqlite("Data Source=:memory:")));

    [Fact]
    public void On_sql_server_each_required_column_starts_at_what_the_release_before_reads()
    {
        const string offline = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

        Assert.Equal(
            ("N''", "SYSUTCDATETIME()", "SYSUTCDATETIME()", "CAST(SYSUTCDATETIME() AS date)", "0", NoGuid, "N'[]'", "N'[]'", "N'Sea'", "5"),
            Defaults(static o => o.UseSqlServer(offline), static o => o.UseSqlServer(offline)));
    }

    [Fact]
    public void On_postgres_each_required_column_starts_at_what_the_release_before_reads()
    {
        const string offline = "Host=localhost;Database=rask;Username=rask;Password=x";

        Assert.Equal(
            ("''", "now()", "now()", "CAST(now() AT TIME ZONE 'UTC' AS date)", "FALSE", NoGuid, "'{}'", "'[]'", "'Sea'", "5"),
            Defaults(static o => o.UseNpgsql(offline), static o => o.UseNpgsql(offline)));
    }

    private static (string? Text, string? Bare, string? Moment, string? Day, string? Flag, string? Id, string? Values, string? Lines, string? Enum, string? Stated) Defaults(
        Action<DbContextOptionsBuilder<OverlapBeforeContext>> before, Action<DbContextOptionsBuilder<OverlapExpandContext>> now)
    {
        var old = OptionsLayout.LikeAddDbContext<OverlapBeforeContext>();
        before(old);
        using var was = new OverlapBeforeContext(old.Options);
        RetiredColumns.SnapshotInFlow.Value = was.GetService<IDesignTimeModel>().Model;
        var current = OptionsLayout.LikeAddDbContext<OverlapExpandContext>();
        now(current);
        using var expanding = new OverlapExpandContext(current.Options);
        var model = expanding.GetService<IDesignTimeModel>().Model;

        var tickets = model.FindEntityType(typeof(OverlapTicket))!.GetProperties().Where(Retirement.IsRetired).ToList();
        Assert.Equal(3, tickets.Count);
        Assert.All(tickets, static t => Assert.Equal((true, null), (t.IsNullable, t.GetDefaultValueSql())));

        var parcel = model.FindEntityType(typeof(OverlapParcel))!.GetProperties().Where(Retirement.IsRetired).ToDictionary(static p => p.GetColumnName(), StringComparer.Ordinal);
        Assert.All(parcel.Values.Where(static p => p.GetColumnName() != "remark"), static p => Assert.False(p.IsNullable));
        return (Default("note"), Default("arrived_at"), Default("seen_at"), Default("due_on"), Default("fragile"), Default("courier"), Default("tags"), Default("lines"), Default("route"),
            Default("priority"));

        string? Default(string column) => parcel[column].GetDefaultValueSql();
    }
}
