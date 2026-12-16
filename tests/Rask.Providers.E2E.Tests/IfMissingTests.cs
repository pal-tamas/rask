using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Hand = Rask.Data.Tests.Shapes.HandReferenced;
using Referenced = Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     Which adds of a migration Rask marks to run only when the database lacks the object — the keys and indexes its own
///     conventions make, on a table already there — and the guarded SQL each server provider writes for them.
/// </summary>
/// <remarks>Proved without a server: the differ and the generators need a provider but no connection.</remarks>
public sealed class IfMissingModelTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    [Fact]
    public void The_tenant_key_of_a_table_already_there_is_added_behind_a_check_on_sql_server()
    {
        using var db = Agencies(static o => o.UseRaskSqlServerAt(OfflineSqlServer));
        var add = IfMissingParityTests.TenantKey(db);

        var sql = Sql(db, add);

        Assert.True(IfMissing.IsMarked(add));
        Assert.StartsWith("IF OBJECT_ID(N'", sql, StringComparison.Ordinal);
        Assert.Contains("', N'F') IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains($"ADD CONSTRAINT [{add.Name}] FOREIGN KEY", sql, StringComparison.Ordinal);
        Assert.Contains($"PRINT N'Rask: the foreign key {add.Name} is on", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_tenant_key_of_a_table_already_there_is_added_behind_a_check_on_postgresql()
    {
        using var db = Agencies(static o => o.UseRaskPostgresAt(OfflinePostgres));
        var add = IfMissingParityTests.TenantKey(db);

        var sql = Sql(db, add);

        Assert.True(IfMissing.IsMarked(add));
        Assert.Contains("DO $rask$", sql, StringComparison.Ordinal);
        Assert.Contains($"SELECT 1 FROM pg_constraint WHERE conname = '{add.Name}'", sql, StringComparison.Ordinal);
        Assert.Contains("FOREIGN KEY", sql, StringComparison.Ordinal);
        Assert.Contains($"RAISE NOTICE 'Rask: the foreign key {add.Name} is on", sql, StringComparison.Ordinal);
        Assert.Contains("END $rask$;", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_BelongsTo_key_and_its_index_are_marked_and_a_hand_written_one_is_not()
    {
        using var referenced = new Referenced.ReferencedQuarryContext(
            new DbContextOptionsBuilder<Referenced.ReferencedQuarryContext>().UseSqlServer(OfflineSqlServer).Options);
        using var hand = new Hand.HandReferencedQuarryContext(
            new DbContextOptionsBuilder<Hand.HandReferencedQuarryContext>().UseSqlServer(OfflineSqlServer).Options);
        var ours = KeyAndIndex(referenced);
        var theirs = KeyAndIndex(hand);

        IfMissing.Mark(ours, Model(referenced));
        IfMissing.Mark(theirs, Model(hand));

        Assert.All(ours, static o => Assert.True(IfMissing.IsMarked(o)));
        Assert.All(theirs, static o => Assert.False(IfMissing.IsMarked(o)));
    }

    [Fact]
    public void Nothing_on_a_table_the_migration_creates_is_marked()
    {
        using var db = Agencies(static o => o.UseRaskSqlServerAt(OfflineSqlServer));

        var operations = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, Model(db));

        Assert.Contains(operations, static o => o is AddForeignKeyOperation);
        Assert.DoesNotContain(operations, IfMissing.IsMarked);
    }

    // A dig's key to its excavator, as EF Core's differ adds it to a table already there, and the index over its column.
    private static List<MigrationOperation> KeyAndIndex(DbContext db)
    {
        var key = Model(db).Tables.SelectMany(static t => t.ForeignKeyConstraints)
            .Single(static k => k.Columns.Any(static c => c.Name.Contains("Excavator", StringComparison.OrdinalIgnoreCase)) &&
                                k.Table.Name.Contains("Dig", StringComparison.OrdinalIgnoreCase));
        var index = key.Table.Indexes.First(i => i.Columns.Select(static c => c.Name).SequenceEqual(key.Columns.Select(static c => c.Name)));
        return [AddForeignKeyOperation.CreateFrom(key), CreateIndexOperation.CreateFrom(index)];
    }

    private static AgencyDbContext Agencies(
        Func<DbContextOptionsBuilder<AgencyDbContext>, DbContextOptionsBuilder<AgencyDbContext>> provider)
    {
        IfMissingParityTests.TheTenantIsTheAgency();
        return ProviderLeg.Shaped(provider, static o => new AgencyDbContext(o));
    }

    private static IRelationalModel Model(DbContext db) => db.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private static string Sql(DbContext db, MigrationOperation operation) =>
        string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate([operation], db.Model).Select(static c => c.CommandText));
}

/// <summary>
///     On each server, a key or an index of Rask's conventions that the database has already is kept by the migration
///     that adds it again — the snapshot that lost it no longer stops the migration — and one it lacks is added.
/// </summary>
public abstract class IfMissingParityTests(ProviderLeg leg) : ParityTests<AgencyDbContext>(leg)
{
    [Fact]
    public async Task A_tenant_key_the_database_has_already_is_kept_by_the_migration_that_adds_it_again()
    {
        RequireServer();
        await using var db = Open();
        var add = TenantKey(db);

        await Run(db, add);
        await Run(db, add);

        await AssertTheKeyHolds(db);
    }

    [Fact]
    public async Task A_tenant_key_the_database_lost_is_added_back()
    {
        RequireServer();
        await using var db = Open();
        var add = TenantKey(db);
        await Run(db, new DropForeignKeyOperation { Name = add.Name, Table = add.Table, Schema = add.Schema });

        await Run(db, add);

        await AssertTheKeyHolds(db);
    }

    [Fact]
    public async Task An_index_over_the_tenant_key_is_created_once_and_kept_the_second_time()
    {
        RequireServer();
        await using var db = Open();
        var key = TenantKey(db);
        var index = new CreateIndexOperation { Name = "ix_voyages_tenant_drift", Table = key.Table, Schema = key.Schema, Columns = key.Columns };
        IfMissing.Mark([index], db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        await Run(db, index);
        await Run(db, index);

        Assert.True(IfMissing.IsMarked(index));
    }

    /// <summary>The agency is the app's tenant, as the generated registration of the aggregate that derives TenantAggregate names it.</summary>
    internal static void TheTenantIsTheAgency() =>
        CurrentRows.Use(new CurrentRow<AgencyRead, string>(
            CurrentRowKind.Tenant, typeof(Agency), static key => row => row.Id == key, static row => row.Id));

    /// <summary>The voyages' key to their agency, as a migration whose snapshot lost it adds it to the table again.</summary>
    internal static AddForeignKeyOperation TenantKey(DbContext db)
    {
        var model = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var ((table, schema), (column, reference)) = Assert.Single(TenantReference.In(model));
        var add = reference.On(table, schema, column);
        IfMissing.Mark([add], model);
        return add;
    }

    private protected override AgencyDbContext Open()
    {
        TheTenantIsTheAgency();
        return Leg.Open<AgencyDbContext>(o => new AgencyDbContext(o));
    }

    private static async Task Run(DbContext db, MigrationOperation operation)
    {
        foreach (var command in db.GetService<IMigrationsSqlGenerator>().Generate([operation], db.Model))
        {
            await db.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        }
    }

    // A voyage of an agency that is not there is refused: the key is on the table.
    private static async Task AssertTheKeyHolds(AgencyDbContext db)
    {
        var missing = Guid.NewGuid();
        using var inIt = TenantInFlight.Use(missing);

        db.Add(Voyage.Of(missing));

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerIfMissingParityTests() : IfMissingParityTests(ProviderLeg.SqlServer("rask_e2e_if_missing"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresIfMissingParityTests() : IfMissingParityTests(ProviderLeg.Postgres(AgencyDbContext.Schema));
