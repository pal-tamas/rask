using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data.Tests;

/// <summary>A queue row as a battery stored it before its key was the app's: numbered by the store.</summary>
public sealed class NumberedTicket
{
    public long Id { get; set; }

    public string Subject { get; set; } = "";

    public Guid? UserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public Guid? ClaimToken { get; set; }
}

/// <summary>The same row today: a Guid key Rask makes before the insert.</summary>
public sealed class GuidTicket
{
    public Guid Id { get; set; }

    public string Subject { get; set; } = "";

    public Guid? UserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public Guid? ClaimToken { get; set; }
}

/// <summary>The table before: an identity key.</summary>
public sealed class NumberedTicketContext(DbContextOptions<NumberedTicketContext> options) : DbContext(options)
{
    public DbSet<NumberedTicket> Tickets => Set<NumberedTicket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<NumberedTicket>(b =>
        {
            b.ToTable("Tickets");
            b.HasIndex(x => new { x.ProcessedAt, x.Id });
        });
}

/// <summary>
///     The table after, marked for the rebuild: <paramref name="keepBy" /> null drops the rows, <paramref name="history" />
///     false carries only the waiting ones; a waiting row is carried without its claim.
/// </summary>
public sealed class GuidTicketContext(DbContextOptions<GuidTicketContext> options, string? keepBy, bool marked = true, bool history = true) : DbContext(options)
{
    public DbSet<GuidTicket> Tickets => Set<GuidTicket>();

    // Rask's differ and a model per context, as ValueCollectionNullabilityTests lays them out: one shared options
    // shape, never one more EF Core service provider (ServiceProviderBudget).
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => optionsBuilder.WithRaskDiffer();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<GuidTicket>(b =>
        {
            b.ToTable("Tickets");
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => new { x.ProcessedAt, x.Id });
            if (marked)
            {
                b.RebuildsStoreKey(nameof(GuidTicket.ProcessedAt), keepBy, history, nameof(GuidTicket.ClaimToken));
            }
        });
}

/// <summary>
///     A battery table whose key turns from a store-numbered integer into a client-made Guid is rebuilt by its migration:
///     a waiting row carried over without its claim, its processed rows kept under ids made from their time, or dropped as
///     history — and refused while a row waits only where no row can be carried.
/// </summary>
public sealed class StoreKeyRebuildTests : IDisposable
{
    private static readonly DateTime Monday = new(2026, 11, 23, 8, 30, 15, 250, DateTimeKind.Utc);

    private static readonly Guid Owner = Guid.Parse("3e18ad13-d95e-4808-97bd-918b457c006b");

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public StoreKeyRebuildTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void The_key_change_is_a_rebuild_opened_by_the_exclusive_marker_not_an_altered_column()
    {
        using var before = Numbered();
        using var after = Guids(nameof(GuidTicket.CreatedAt));

        var operations = Differences(before, after);

        var aside = Assert.IsType<SqlOperation>(operations[0]).Sql;
        Assert.StartsWith(ExclusiveMigrations.Prefix + ": rebuilds the key of \"Tickets\" as a client-made Guid", aside, StringComparison.Ordinal);
        Assert.Contains("CASE WHEN rask_rows.\"ProcessedAt\" IS NULL THEN NULL ELSE rask_rows.\"ClaimToken\" END", aside, StringComparison.Ordinal);
        Assert.DoesNotContain("still waiting", aside, StringComparison.Ordinal);
        Assert.IsType<DropTableOperation>(operations[1]);
        Assert.IsType<CreateTableOperation>(operations[2]);
        Assert.Contains(operations, static o => o is CreateIndexOperation);
        Assert.StartsWith("INSERT INTO \"Tickets\"", Assert.IsType<SqlOperation>(operations[^1]).Sql, StringComparison.Ordinal);
        Assert.DoesNotContain(operations, static o => o is AlterColumnOperation);
        Assert.True(ExclusiveMigrations.IsExclusive(new Written(operations)));
    }

    [Fact]
    public void A_table_the_model_does_not_mark_is_left_to_EF_Core()
    {
        using var before = Numbered();
        using var unmarked = new GuidTicketContext(OptionsLayout.LikeAddDbContext<GuidTicketContext>().UseSqlite(_connection).Options, null, marked: false);
        using var after = Guids(nameof(GuidTicket.CreatedAt));

        var altered = Differences(before, unmarked);
        var again = Differences(after, after);

        Assert.Contains(altered, static o => o is AlterColumnOperation);
        Assert.DoesNotContain(altered, static o => o is SqlOperation);
        Assert.Empty(again);
    }

    [Fact]
    public async Task A_waiting_row_is_carried_over_under_a_v7_id_without_its_claim()
    {
        using var before = Numbered();
        using var after = Guids(nameof(GuidTicket.CreatedAt));
        await SeedAsync(before, waiting: true);

        await MigrateAsync(before, after);

        var rows = await after.Tickets.OrderBy(t => t.Id).ToListAsync(Cancellation);
        Assert.Equal(["later", "waiting"], rows.Select(r => r.Subject));
        Assert.Equal(Expected(Monday, 9), rows[1].Id);
        Assert.Null(rows[1].ProcessedAt);
        Assert.Null(rows[1].ClaimToken);
        Assert.Equal(Owner, rows[0].ClaimToken);
    }

    [Fact]
    public async Task Without_history_only_the_waiting_rows_are_carried_over()
    {
        using var before = Numbered();
        using var after = Guids(nameof(GuidTicket.CreatedAt), history: false);
        await SeedAsync(before, waiting: true);

        await MigrateAsync(before, after);

        var carried = Assert.Single(await after.Tickets.ToListAsync(Cancellation));
        Assert.Equal("waiting", carried.Subject);
        Assert.Null(carried.ClaimToken);
    }

    [Fact]
    public async Task A_waiting_row_refuses_the_migration_where_no_row_is_carried_and_leaves_the_table_as_it_was()
    {
        using var before = Numbered();
        using var after = Guids(keepBy: null);
        await SeedAsync(before, waiting: true);

        var refused = await Assert.ThrowsAsync<SqliteException>(() => MigrateAsync(before, after));

        Assert.Contains("rows with no ProcessedAt are still waiting", refused.Message, StringComparison.Ordinal);
        Assert.Equal(2, await before.Tickets.CountAsync(Cancellation));
    }

    [Fact]
    public async Task Processed_rows_are_kept_under_v7_ids_made_from_their_time_in_that_order()
    {
        using var before = Numbered();
        using var after = Guids(nameof(GuidTicket.CreatedAt));
        await SeedAsync(before, waiting: false);

        await MigrateAsync(before, after);

        var rows = await after.Tickets.OrderBy(t => t.Id).ToListAsync(Cancellation);
        Assert.Equal(["earlier", "later", "later still"], rows.Select(r => r.Subject));
        Assert.All(rows, r => Assert.Equal(7, r.Id.Version));
        Assert.Equal(Monday.AddMinutes(-5), rows[0].CreatedAt);
        Assert.Equal(Expected(Monday.AddMinutes(-5), 2), rows[0].Id);
        Assert.Equal(Expected(Monday, 3), rows[2].Id);
        Assert.Equal(Owner, rows[0].UserId);
    }

    [Fact]
    public async Task Rows_that_are_history_are_dropped_with_the_table()
    {
        using var before = Numbered();
        using var after = Guids(keepBy: null);
        await SeedAsync(before, waiting: false);

        await MigrateAsync(before, after);

        Assert.Equal(0, await after.Tickets.CountAsync(Cancellation));
        after.Tickets.Add(new GuidTicket { Id = Guid.CreateVersion7(), Subject = "new", CreatedAt = Monday });
        await after.SaveChangesAsync(Cancellation);
    }

    // The id a kept row gets: its millisecond, version 7, then its old number.
    private static Guid Expected(DateTime at, long number)
    {
        var ms = new DateTimeOffset(at).ToUnixTimeMilliseconds().ToString("x12", System.Globalization.CultureInfo.InvariantCulture);
        var old = number.ToString("x15", System.Globalization.CultureInfo.InvariantCulture);
        return Guid.Parse($"{ms[..8]}-{ms[8..]}-7000-8{old[..3]}-{old[3..]}");
    }

    private static async Task SeedAsync(NumberedTicketContext before, bool waiting)
    {
        await before.Database.EnsureCreatedAsync(Cancellation);

        // Numbered out of time order: the kept ids sort by the time first, the old number second.
        // A processed row's claim stays as it was; a waiting one's is released.
        before.Tickets.Add(new NumberedTicket { Id = 1, Subject = "later", CreatedAt = Monday, ProcessedAt = Monday, ClaimToken = waiting ? Owner : null });
        if (waiting)
        {
            before.Tickets.Add(new NumberedTicket { Id = 9, Subject = "waiting", CreatedAt = Monday, ClaimToken = Guid.CreateVersion7() });
        }
        else
        {
            before.Tickets.Add(new NumberedTicket { Id = 2, Subject = "earlier", CreatedAt = Monday.AddMinutes(-5), ProcessedAt = Monday, UserId = Owner });
            before.Tickets.Add(new NumberedTicket { Id = 3, Subject = "later still", CreatedAt = Monday, ProcessedAt = Monday });
        }

        await before.SaveChangesAsync(Cancellation);
    }

    private async Task MigrateAsync(NumberedTicketContext before, GuidTicketContext after)
    {
        var commands = after.GetService<IMigrationsSqlGenerator>()
            .Generate(Differences(before, after), after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>()
            .ExecuteNonQueryAsync(commands, after.GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalConnection>(), Cancellation);
    }

    private static IReadOnlyList<MigrationOperation> Differences(DbContext before, GuidTicketContext after) =>
        after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private NumberedTicketContext Numbered() =>
        new(OptionsLayout.LikeAddDbContext<NumberedTicketContext>().UseSqlite(_connection).Options);

    private GuidTicketContext Guids(string? keepBy, bool history = true) =>
        new(OptionsLayout.LikeAddDbContext<GuidTicketContext>().UseSqlite(_connection).Options, keepBy, history: history);

    private sealed class Written(IReadOnlyList<MigrationOperation> operations) : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(operations);
    }
}
