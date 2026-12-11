using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data.Tests;

/// <summary>
///     An app's numbered tenants and users moved to Guid keys in place: the differ marks each column, SQLite writes each
///     number <c>n</c> as <c>TenantNumber.ToGuid(n)</c> after its table rebuilds, and SQL Server and PostgreSQL move each
///     column through one of its own.
/// </summary>
public sealed class NumbersToGuidsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public NumbersToGuidsTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task On_SQLite_every_number_becomes_the_guid_of_that_number_and_every_reference_still_resolves()
    {
        await using var before = Numbered();
        await before.Database.EnsureCreatedAsync(Cancellation);
        var shop = new NumberedShop { Name = "acme" };
        before.Add(shop);
        await before.SaveChangesAsync(Cancellation);
        var admin = new NumberedClerk { Name = "admin" };
        var ada = new NumberedClerk { Name = "ada", ShopId = shop.Id };
        before.AddRange(admin, ada);
        await before.SaveChangesAsync(Cancellation);
        before.Add(new NumberedSlip { Text = "by the administrator", ShopId = shop.Id, ClerkId = admin.Id, ReviewerId = ada.Id });
        await before.SaveChangesAsync(Cancellation);
        await using var after = Guids();

        await MigrateOnSqliteAsync(before, after);

        var slip = await after.Slips.AsNoTracking().SingleAsync(Cancellation);
        Assert.Equal(TenantNumber.ToGuid(shop.Id), slip.ShopId);
        Assert.Equal(TenantNumber.ToGuid(admin.Id), slip.ClerkId);
        Assert.Equal(TenantNumber.ToGuid(ada.Id), slip.ReviewerId);
        Assert.Null((await after.Clerks.AsNoTracking().SingleAsync(c => c.Id == TenantNumber.ToGuid(admin.Id), Cancellation)).ShopId);
        Assert.Equal("acme", (await after.Shops.AsNoTracking().SingleAsync(s => s.Id == slip.ShopId, Cancellation)).Name);
        Assert.Empty(await after.Database.SqlQueryRaw<string>("SELECT \"table\" AS Value FROM pragma_foreign_key_check").ToListAsync(Cancellation));
    }

    [Fact]
    public void The_differ_marks_each_column_that_held_a_number_and_the_migration_is_exclusive()
    {
        using var before = Numbered();
        using var after = Guids();

        var operations = Differences(before, after);

        Assert.Equal(6, operations.Count(NumbersToGuids.IsMarked));
        Assert.DoesNotContain(operations, static o => o is SqlOperation);
        Assert.True(ExclusiveMigrations.IsExclusive(new Written(operations)));
        Assert.False(ExclusiveMigrations.IsExclusive(new Written([])));
    }

    [Fact]
    public void On_PostgreSQL_each_column_moves_through_one_of_its_own_and_its_keys_are_made_again()
    {
        using var before = Numbered();
        using var after = Guids();
        var operations = Differences(before, after);

        var moved = NumbersToGuids.Moved(operations, Model(after), ProviderNames.Postgres, Helper(after));

        var sql = string.Join("\n", moved.OfType<SqlOperation>().Select(static s => s.Sql));
        Assert.DoesNotContain(moved, NumbersToGuids.IsMarked);
        Assert.Contains(moved, static o => o is AddColumnOperation a && a.Name.EndsWith("_rask_guid", StringComparison.Ordinal));
        Assert.Contains(moved, static o => o is RenameColumnOperation);
        Assert.Contains(moved, static o => o is AddPrimaryKeyOperation);
        Assert.Contains(moved, static o => o is AddForeignKeyOperation);
        Assert.Contains(moved, static o => o is CreateIndexOperation);
        Assert.Contains("lpad(to_hex(CAST(", sql, StringComparison.Ordinal);
        Assert.Contains("DROP CONSTRAINT IF EXISTS", sql, StringComparison.Ordinal);
        Assert.Contains("DROP INDEX IF EXISTS", sql, StringComparison.Ordinal);
        Assert.Contains("SET NOT NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void On_SQL_Server_the_drops_ask_whether_the_database_has_them()
    {
        using var before = Numbered();
        using var after = Guids();
        var operations = Differences(before, after);

        var moved = NumbersToGuids.Moved(operations, Model(after), ProviderNames.SqlServer, Helper(after));

        var sql = string.Join("\n", moved.OfType<SqlOperation>().Select(static s => s.Sql));
        Assert.Contains("IF EXISTS (SELECT 1 FROM sys.objects WHERE name = ", sql, StringComparison.Ordinal);
        Assert.Contains("AS binary(8)) AS uniqueidentifier)", sql, StringComparison.Ordinal);
        Assert.Contains("NOT NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_migration_with_nothing_marked_is_left_as_it_is_and_a_marked_one_with_no_model_is_refused()
    {
        using var before = Numbered();
        using var after = Guids();
        var operations = Differences(before, after);
        IReadOnlyList<MigrationOperation> plain = [new SqlOperation { Sql = "SELECT 1;" }];

        var untouched = NumbersToGuids.Moved(plain, model: null, ProviderNames.Postgres, Helper(after));
        var refused = Record.Exception(() => NumbersToGuids.Moved(operations, model: null, ProviderNames.Postgres, Helper(after)));

        Assert.Same(plain, untouched);
        Assert.Null(NumbersToGuids.RewrittenOnSqlite(plain, Model(after), Helper(after)));
        Assert.Contains("rask db add", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
    }

    private static async Task MigrateOnSqliteAsync(NumberedContext before, MovedContext after)
    {
        var operations = Differences(before, after);
        var model = Model(after);
        var generator = after.GetService<IMigrationsSqlGenerator>();
        var commands = generator.Generate(operations, model).ToList();
        commands.AddRange(generator.Generate([NumbersToGuids.RewrittenOnSqlite(operations, model, Helper(after))!], model));

        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Cancellation);
    }

    private static IReadOnlyList<MigrationOperation> Differences(DbContext before, DbContext after) =>
        after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(), Model(after).GetRelationalModel());

    private static IModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static ISqlGenerationHelper Helper(DbContext context) => context.GetService<ISqlGenerationHelper>();

    private NumberedContext Numbered() =>
        new(OptionsLayout.LikeAddDbContext<NumberedContext>().UseSqlite(_connection).WithRaskDiffer().Options);

    private MovedContext Guids() =>
        new(OptionsLayout.LikeAddDbContext<MovedContext>().UseSqlite(_connection).WithRaskDiffer().Options);

    private sealed class Written(IReadOnlyList<MigrationOperation> operations) : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(operations);
    }

    private sealed class NumberedShop
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class NumberedClerk
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int? ShopId { get; set; }
    }

    private sealed class NumberedSlip
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public int ShopId { get; set; }

        public int ClerkId { get; set; }

        public int? ReviewerId { get; set; }
    }

    private sealed class MovedShop
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class MovedClerk
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";

        public Guid? ShopId { get; set; }
    }

    private sealed class MovedSlip
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public Guid ShopId { get; set; }

        public Guid ClerkId { get; set; }

        public Guid? ReviewerId { get; set; }
    }

    private sealed class NumberedContext(DbContextOptions<NumberedContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<NumberedShop>(b => b.ToTable("Shops"));
            modelBuilder.Entity<NumberedClerk>(b =>
            {
                b.ToTable("Clerks");
                b.HasOne<NumberedShop>().WithMany().HasForeignKey(c => c.ShopId).OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(c => new { c.ShopId, c.Name }).IsUnique();
            });
            modelBuilder.Entity<NumberedSlip>(b =>
            {
                b.ToTable("Slips");
                b.HasOne<NumberedShop>().WithMany().HasForeignKey(s => s.ShopId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne<NumberedClerk>().WithMany().HasForeignKey(s => s.ClerkId).OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(s => s.ReviewerId);
            });
        }
    }

    private sealed class MovedContext(DbContextOptions<MovedContext> options) : DbContext(options)
    {
        public DbSet<MovedShop> Shops => Set<MovedShop>();

        public DbSet<MovedClerk> Clerks => Set<MovedClerk>();

        public DbSet<MovedSlip> Slips => Set<MovedSlip>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<MovedShop>(b =>
            {
                b.ToTable("Shops");
                b.Property(s => s.Id).ValueGeneratedNever();
            });
            modelBuilder.Entity<MovedClerk>(b =>
            {
                b.ToTable("Clerks");
                b.Property(c => c.Id).ValueGeneratedNever();
                b.HasOne<MovedShop>().WithMany().HasForeignKey(c => c.ShopId).OnDelete(DeleteBehavior.Restrict);
                b.HasIndex(c => new { c.ShopId, c.Name }).IsUnique();
            });
            modelBuilder.Entity<MovedSlip>(b =>
            {
                b.ToTable("Slips");
                b.HasOne<MovedShop>().WithMany().HasForeignKey(s => s.ShopId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne<MovedClerk>().WithMany().HasForeignKey(s => s.ClerkId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne<MovedClerk>().WithMany().HasForeignKey(s => s.ReviewerId).OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
