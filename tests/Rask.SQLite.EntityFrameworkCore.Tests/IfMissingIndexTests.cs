using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>
///     An index Rask's conventions own, which a migration whose snapshot lost it creates again, is created
///     <c>IF NOT EXISTS</c> on SQLite: the database that kept it is migrated, not stopped on the name.
/// </summary>
public sealed class IfMissingIndexTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-if-missing-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _keeper.OpenAsync(Ct);
        await using var command = _keeper.CreateCommand();
        command.CommandText = "CREATE TABLE lorries (id TEXT PRIMARY KEY, tenant_id TEXT); CREATE INDEX ix_lorries_tenant_id ON lorries (tenant_id);";
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _keeper.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_marked_index_the_database_has_already_is_kept()
    {
        await using var db = Open();
        var index = Index(marked: true);

        var sql = Sql(db, index);
        await db.Database.ExecuteSqlRawAsync(sql, Ct);

        Assert.StartsWith("CREATE INDEX IF NOT EXISTS \"ix_lorries_tenant_id\" ON \"lorries\" (\"tenant_id\")", sql, StringComparison.Ordinal);
        Assert.Equal(1L, await Indexes(db));
    }

    [Fact]
    public async Task An_index_of_the_app_s_own_still_stops_on_a_name_the_database_has()
    {
        await using var db = Open();
        var index = Index(marked: false);

        var refused = await Record.ExceptionAsync(() => db.Database.ExecuteSqlRawAsync(Sql(db, index), Ct));

        Assert.Contains("already exists", Assert.IsType<SqliteException>(refused).Message, StringComparison.Ordinal);
    }

    private static CreateIndexOperation Index(bool marked)
    {
        var index = new CreateIndexOperation { Name = "ix_lorries_tenant_id", Table = "lorries", Columns = ["tenant_id"] };
        if (marked)
        {
            index[IfMissing.Annotation] = true;
        }

        return index;
    }

    private static string Sql(DbContext db, MigrationOperation operation) =>
        string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate([operation], db.Model).Select(static c => c.CommandText));

    private static async Task<long> Indexes(DbContext db)
    {
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(Ct);
        await using var count = connection.CreateCommand();
        count.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_lorries_tenant_id'";
        return (long)(await count.ExecuteScalarAsync(Ct))!;
    }

    private EmptyContext Open() =>
        new(new DbContextOptionsBuilder<EmptyContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);

    private sealed class EmptyContext(DbContextOptions<EmptyContext> options) : DbContext(options);
}
