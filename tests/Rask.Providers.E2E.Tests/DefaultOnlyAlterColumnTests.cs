using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A yard move: its state read by a filtered index, as an app's <c>Transaction.state</c> is by <c>Transaction_moved_yard_idx</c>.</summary>
public sealed class YardMove
{
    public int Id { get; set; }

    public int State { get; set; }

    public int YardId { get; set; }
}

/// <summary>The moves' table, mapped as it is: the state defaulting to 0 through a named constraint, or as the migration leaves it.</summary>
internal static class YardMoves
{
    internal const string Schema = "rask_default_only_alter";
    internal const string Table = "yard_moves";
    internal const string MovedIndex = "yard_moves_moved_yard_idx";

    internal static void Map(ModelBuilder modelBuilder, DatabaseFacade database, Action<Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<int>> state)
    {
        if (database.IsNpgsql())
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        var move = modelBuilder.Entity<YardMove>();
        move.ToTable(Table);
        move.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        move.Property(m => m.YardId).HasColumnName("yard_id");
        state(move.Property(m => m.State).HasColumnName("state"));

        // One move in the moved state per yard: a filter that reads the column the migration alters.
        move.HasIndex(m => m.YardId).IsUnique().HasFilter("state = 1").HasDatabaseName(MovedIndex);
    }
}

/// <summary>Before: the state defaults to 0, its constraint named as a database made by another tool names it.</summary>
public sealed class YardMovesBefore(DbContextOptions<YardMovesBefore> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        YardMoves.Map(modelBuilder, Database, static state => state.HasDefaultValue(0).Metadata.SetDefaultConstraintName("yard_moves_state_df"));
}

/// <summary>After the migration: the default dropped (the C# initializer says it now).</summary>
public sealed class YardMovesDefaultDropped(DbContextOptions<YardMovesDefaultDropped> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => YardMoves.Map(modelBuilder, Database, static _ => { });
}

/// <summary>After a migration that changes the default to 2.</summary>
public sealed class YardMovesDefaultChanged(DbContextOptions<YardMovesDefaultChanged> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        YardMoves.Map(modelBuilder, Database, static state => state.HasDefaultValue(2).Metadata.SetDefaultConstraintName("yard_moves_state_df"));
}

/// <summary>
///     A migration that changes only a column's default, with a filtered index reading that column, runs on every provider
///     (SQL Server's <c>ALTER COLUMN</c> of <c>Transaction.state</c> failed under
///     <c>Transaction_moved_yard_idx</c>): the default goes or changes, and the index stays as it was.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class DefaultOnlyAlterColumnTests(ProviderLeg leg) : ParityTests<YardMovesBefore>(leg)
{
    [Fact]
    public async Task A_default_dropped_under_a_filtered_index_goes_and_the_index_stays()
    {
        RequireServer();
        await using (var before = Open())
        {
            await Exec(before, "INSERT INTO {0} (id, yard_id) VALUES (1, 7)");
        }

        await using var after = Leg.Open<YardMovesDefaultDropped>(static o => new YardMovesDefaultDropped(o));
        await MigrateAsync(after);

        await Assert.ThrowsAnyAsync<DbException>(() => Exec(after, "INSERT INTO {0} (id, yard_id) VALUES (2, 7)"));
        await IndexStands(after);
        Assert.Equal(0, await StateOf(after, 1));
    }

    [Fact]
    public async Task A_default_changed_under_a_filtered_index_is_the_new_one_and_the_index_stays()
    {
        RequireServer();
        await using (var before = Open())
        {
            await Exec(before, "INSERT INTO {0} (id, yard_id) VALUES (1, 7)");
        }

        await using var after = Leg.Open<YardMovesDefaultChanged>(static o => new YardMovesDefaultChanged(o));
        await MigrateAsync(after);
        await Exec(after, "INSERT INTO {0} (id, yard_id) VALUES (2, 8)");

        Assert.Equal(0, await StateOf(after, 1));
        Assert.Equal(2, await StateOf(after, 2));
        await IndexStands(after);
    }

    private protected override YardMovesBefore Open() => Leg.Open<YardMovesBefore>(static o => new YardMovesBefore(o));

    // The before model to the after one, through the provider's differ and its generator, as a migration runs.
    private async Task MigrateAsync(DbContext after)
    {
        await using var before = Open();
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
        Assert.Contains(operations, static o => o is Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation);
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    // The filtered index is there and filters as it did: two moves of one yard fit, but not two moved ones.
    private static async Task IndexStands(DbContext db)
    {
        await Exec(db, "INSERT INTO {0} (id, yard_id, state) VALUES (10, 9, 0)");
        await Exec(db, "INSERT INTO {0} (id, yard_id, state) VALUES (11, 9, 1)");
        await Exec(db, "INSERT INTO {0} (id, yard_id, state) VALUES (12, 9, 0)");
        await Assert.ThrowsAnyAsync<DbException>(() => Exec(db, "INSERT INTO {0} (id, yard_id, state) VALUES (13, 9, 1)"));
    }

    private static async Task<int> StateOf(DbContext db, int id) =>
        (await db.Set<YardMove>().AsNoTracking().SingleAsync(m => m.Id == id, Ct)).State;

    // {0} is the table, delimited as the provider writes it.
    private static Task Exec(DbContext db, string sql) =>
        db.Database.ExecuteSqlRawAsync(sql.Replace("{0}", Table(db), StringComparison.Ordinal), Ct);

    private static string Table(DbContext db) =>
        db.GetService<ISqlGenerationHelper>().DelimitIdentifier(YardMoves.Table, db.Database.IsNpgsql() ? YardMoves.Schema : null);
}

public sealed class SqliteDefaultOnlyAlterColumnTests() : DefaultOnlyAlterColumnTests(ProviderLeg.Sqlite("default-only-alter"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDefaultOnlyAlterColumnTests() : DefaultOnlyAlterColumnTests(ProviderLeg.SqlServer("rask_e2e_default_only_alter"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresDefaultOnlyAlterColumnTests() : DefaultOnlyAlterColumnTests(ProviderLeg.Postgres(YardMoves.Schema));
