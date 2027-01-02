using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A context with a table of its own, for the schema the leg resets; the tests make their tables by hand.</summary>
public sealed class UniqueKeyContext(DbContextOptions<UniqueKeyContext> options) : DbContext(options)
{
    public const string Schema = "rask_drop_unique_key";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsNpgsql())
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<UniqueKeyRow>();
    }
}

/// <summary>A row of the context's own table.</summary>
public sealed class UniqueKeyRow
{
    public int Id { get; set; }
}

/// <summary>
///     <c>b.DropUniqueKey(name, table)</c> on each provider (a database that lived through a tool's
///     migrations holds its keys as UNIQUE constraints, a fresh one as indexes): a key held as a constraint and one held as an index
///     are both dropped by the one call, a second run drops nothing and does not fail, and a key the table never had is no
///     error.
/// </summary>
public abstract class DropUniqueKeyTests(ProviderLeg leg, bool constraints) : ParityTests<UniqueKeyContext>(leg)
{
    [Fact]
    public async Task A_unique_key_held_as_an_index_is_dropped_and_a_second_run_does_nothing()
    {
        RequireServer();
        await using var db = Open();
        await Exec(db, $"CREATE TABLE {Table(db, "yards_i")} (name INT NOT NULL)");
        await Exec(db, $"CREATE UNIQUE INDEX {Name(db, "uq_yards_i_name")} ON {Table(db, "yards_i")} (name)");

        await Drop(db, "uq_yards_i_name", "yards_i");
        await Drop(db, "uq_yards_i_name", "yards_i");

        await TwoOfOneValueFit(db, "yards_i");
    }

    [Fact]
    public async Task A_unique_key_held_as_a_constraint_is_dropped_and_a_second_run_does_nothing()
    {
        RequireServer();
        Assert.SkipUnless(constraints, "SQLite keeps a table's own constraints until the table goes; a migration's keys there are indexes.");
        await using var db = Open();
        await Exec(db, $"CREATE TABLE {Table(db, "yards_c")} (name INT NOT NULL, CONSTRAINT {Name(db, "uq_yards_c_name")} UNIQUE (name))");

        await Drop(db, "uq_yards_c_name", "yards_c");
        await Drop(db, "uq_yards_c_name", "yards_c");

        await TwoOfOneValueFit(db, "yards_c");
    }

    [Fact]
    public async Task A_unique_key_the_table_never_had_is_no_error()
    {
        RequireServer();
        await using var db = Open();
        await Exec(db, $"CREATE TABLE {Table(db, "yards_n")} (name INT NOT NULL)");

        await Drop(db, "uq_nowhere", "yards_n");

        await TwoOfOneValueFit(db, "yards_n");
    }

    private protected override UniqueKeyContext Open() => Leg.Open<UniqueKeyContext>(o => new UniqueKeyContext(o));

    private static string? SchemaOf(DbContext db) => db.Database.IsNpgsql() ? UniqueKeyContext.Schema : null;

    private static string Table(DbContext db, string name) => db.GetService<ISqlGenerationHelper>().DelimitIdentifier(name, SchemaOf(db));

    private static string Name(DbContext db, string name) => db.GetService<ISqlGenerationHelper>().DelimitIdentifier(name);

    private static Task Exec(DbContext db, string sql) => db.Database.ExecuteSqlRawAsync(sql, Ct);

    private static async Task Drop(DbContext db, string name, string table)
    {
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.DropUniqueKey(name, table, SchemaOf(db));

        foreach (var command in db.GetService<IMigrationsSqlGenerator>().Generate(builder.Operations, db.Model))
        {
            await db.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        }
    }

    // With the key gone, two rows of one value are let in.
    private static async Task TwoOfOneValueFit(DbContext db, string table)
    {
        await Exec(db, $"INSERT INTO {Table(db, table)} (name) VALUES (7)");
        await Exec(db, $"INSERT INTO {Table(db, table)} (name) VALUES (7)");
    }
}

/// <summary>The SQL each server provider writes for <c>b.DropUniqueKey(…)</c>, read without a server.</summary>
public sealed class DropUniqueKeySqlTests
{
    [Fact]
    public void Sql_server_drops_the_constraint_when_it_finds_one_else_the_index_when_it_finds_that()
    {
        using var db = new UniqueKeyContext(new DbContextOptionsBuilder<UniqueKeyContext>()
            .UseRaskSqlServerAt("Server=(local);Database=rask_model_only;Trusted_Connection=True").Options);

        var sql = Sql(db, "dbo");

        Assert.Contains("IF OBJECT_ID(N'[dbo].[uq_yards_name]', N'UQ') IS NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[yards] DROP CONSTRAINT [uq_yards_name];", sql, StringComparison.Ordinal);
        Assert.Contains("ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'uq_yards_name' AND object_id = OBJECT_ID(N'[dbo].[yards]'))", sql, StringComparison.Ordinal);
        Assert.Contains("DROP INDEX [uq_yards_name] ON [dbo].[yards];", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Postgresql_drops_the_constraint_if_it_exists_then_the_index_if_it_exists()
    {
        using var db = new UniqueKeyContext(new DbContextOptionsBuilder<UniqueKeyContext>()
            .UseRaskPostgresAt("Host=localhost;Database=rask_model_only").Options);

        var sql = Sql(db, "fleet");

        Assert.Contains("ALTER TABLE fleet.yards DROP CONSTRAINT IF EXISTS uq_yards_name;", sql, StringComparison.Ordinal);
        Assert.Contains("DROP INDEX IF EXISTS fleet.uq_yards_name;", sql, StringComparison.Ordinal);
    }

    private static string Sql(DbContext db, string schema)
    {
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.DropUniqueKey("uq_yards_name", "yards", schema);
        return string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate(builder.Operations, db.Model).Select(static c => c.CommandText));
    }
}

public sealed class SqliteDropUniqueKeyTests() : DropUniqueKeyTests(ProviderLeg.Sqlite("drop-unique-key"), constraints: false);

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDropUniqueKeyTests() : DropUniqueKeyTests(ProviderLeg.SqlServer("rask_e2e_drop_unique_key"), constraints: true);

[Collection(PostgresCollection.Name)]
public sealed class PostgresDropUniqueKeyTests() : DropUniqueKeyTests(ProviderLeg.Postgres(UniqueKeyContext.Schema), constraints: true);
