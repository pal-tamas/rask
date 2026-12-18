using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>
///     <c>b.DropUniqueKey(name, table)</c> on SQLite: the index of that name dropped when the database holds it, nothing
///     when it does not; a plain <c>DropIndex</c> is EF Core's, and still stops on a name the database lacks.
/// </summary>
public sealed class DropUniqueKeyTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-drop-unique-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _keeper.OpenAsync(Ct);
        await using var command = _keeper.CreateCommand();
        command.CommandText = "CREATE TABLE tanks (name TEXT NOT NULL); CREATE UNIQUE INDEX uq_tanks_name ON tanks (name);";
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _keeper.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_index_the_database_holds_is_dropped_and_a_second_run_does_nothing()
    {
        await using var db = Open();

        var sql = Sql(db, "uq_tanks_name");
        await db.Database.ExecuteSqlRawAsync(sql, Ct);
        await db.Database.ExecuteSqlRawAsync(sql, Ct);

        Assert.StartsWith("DROP INDEX IF EXISTS \"uq_tanks_name\";", sql, StringComparison.Ordinal);
        Assert.Equal(0L, await Indexes(db));
    }

    [Fact]
    public async Task A_plain_drop_index_of_a_name_the_database_lacks_still_stops()
    {
        await using var db = Open();
        var plain = new DropIndexOperation { Name = "uq_nowhere", Table = "tanks" };

        var refused = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(Generate(db, [plain]), Ct));

        Assert.IsType<SqliteException>(refused);
    }

    private static string Sql(DbContext db, string name)
    {
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.DropUniqueKey(name, "tanks");
        return Generate(db, builder.Operations);
    }

    private static string Generate(DbContext db, IReadOnlyList<MigrationOperation> operations) =>
        string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate(operations, db.Model).Select(static c => c.CommandText));

    private static async Task<long> Indexes(DbContext db)
    {
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(Ct);
        await using var count = connection.CreateCommand();
        count.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'index' AND name = 'uq_tanks_name'";
        return (long)(await count.ExecuteScalarAsync(Ct))!;
    }

    private EmptyContext Open() =>
        new(new DbContextOptionsBuilder<EmptyContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);

    private sealed class EmptyContext(DbContextOptions<EmptyContext> options) : DbContext(options);
}
