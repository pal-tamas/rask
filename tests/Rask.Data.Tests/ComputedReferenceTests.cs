using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.Counted;
using Hand = Rask.Data.Tests.Shapes.HandCounted;

namespace Rask.Data.Tests;

// public References<Tap> Tap => ModifiedTap ?? OriginalTap;: a reference the database computes — one stored
// computed column, TapId, compared with an id, ordered by, indexed and covered like any References, and the same schema
// an app declaring it by hand with b.Computed has today.
public sealed class ComputedReferenceTests : IDisposable
{
    private const string Sqlite = "Data Source=:memory:";

    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void The_getter_is_a_stored_column_the_database_computes_from_the_references()
    {
        using var counted = CountedOn(o => o.UseSqlite(Sqlite));

        var script = counted.Database.GenerateCreateScript();
        var key = counted.Model.FindEntityType(typeof(Draught))!.FindProperty("TapId")!;

        Assert.Contains("AS (COALESCE(\"modified_tap_id\", \"original_tap_id\")) STORED", script, StringComparison.Ordinal);
        Assert.False(key.IsNullable);
        Assert.Null(counted.Model.FindEntityType(typeof(Draught))!.FindProperty(nameof(Draught.Tap)));
        Assert.DoesNotContain(
            counted.Model.FindEntityType(typeof(Draught))!.GetForeignKeys(),
            static f => f.Properties.Any(static p => string.Equals(p.Name, "TapId", StringComparison.Ordinal)));
    }

    [Fact]
    public void On_sql_server_a_required_getter_of_alike_columns_is_ISNULL_and_NOT_NULL()
    {
        using var counted = CountedOn(o => o.UseSqlServer(OfflineSqlServer));

        var script = counted.Database.GenerateCreateScript();

        Assert.Contains("[tap_id] AS ISNULL([modified_tap_id], [original_tap_id]) PERSISTED", script, StringComparison.Ordinal);
    }

    [Fact]
    public void On_sqlite_the_getter_and_a_hand_written_Computed_create_the_same_schema_and_no_migration()
    {
        using var hand = HandOn(o => o.UseSqlite(Sqlite));
        using var counted = CountedOn(o => o.UseSqlite(Sqlite));

        var (forward, back) = ValueObjectMappingDiff.Between(hand, counted);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(counted.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_sql_server_offline_the_getter_and_a_hand_written_Computed_create_the_same_schema_and_no_migration()
    {
        using var hand = HandOn(o => o.UseSqlServer(OfflineSqlServer));
        using var counted = CountedOn(o => o.UseSqlServer(OfflineSqlServer));

        var (forward, back) = ValueObjectMappingDiff.Between(hand, counted);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(counted.Database.GenerateCreateScript()));
    }

    [Fact]
    public void The_index_over_the_getter_is_over_its_column_and_carries_what_it_covers()
    {
        using var counted = CountedOn(o => o.UseSqlServer(OfflineSqlServer));

        var script = counted.Database.GenerateCreateScript();

        Assert.Contains("([tap_id]) INCLUDE ([litres])", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_compares_and_orders_by_what_the_database_computed()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
        var (first, second) = (Tap.Named("1"), Tap.Named("2"));
        await first.Save(cancellationToken: Token);
        await second.Save(cancellationToken: Token);
        var stayed = Draught.At(first, 10m);
        var moved = Draught.At(first, 20m);
        moved.MoveTo(second);
        await stayed.Save(cancellationToken: Token);
        await moved.Save(cancellationToken: Token);
        database.Context.ChangeTracker.Clear();
        var draughts = database.Context.Set<Draught>();

        var atSecond = await draughts.Where(f => f.Tap == second.Id).Select(static f => f.Litres).ToListAsync(Token);
        var stored = await draughts.OrderBy(static f => f.Litres).Select(static f => EF.Property<TapId>(f, "TapId")).ToListAsync(Token);
        var ordered = await draughts.OrderBy(static f => f.Tap).ThenBy(static f => f.Litres).Select(static f => f.Litres).ToListAsync(Token);
        var byColumn = await draughts.OrderBy(static f => EF.Property<TapId>(f, "TapId")).ThenBy(static f => f.Litres).Select(static f => f.Litres).ToListAsync(Token);
        var read = await draughts.FirstAsync(f => f.Id == moved.Id, Token);

        Assert.Equal([20m], atSecond);
        Assert.Equal([first.Id, second.Id], stored);
        Assert.Equal(byColumn, ordered);
        Assert.Equal(second.Id, read.Tap.Id);
    }

    [Fact]
    public async Task Moving_back_is_computed_again_by_the_database()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
        var (first, second) = (Tap.Named("1"), Tap.Named("2"));
        await first.Save(cancellationToken: Token);
        await second.Save(cancellationToken: Token);
        var draught = Draught.At(first, 10m);
        draught.MoveTo(second);
        await draught.Save(cancellationToken: Token);

        draught.MoveTo(null);
        await draught.Save(cancellationToken: Token);
        database.Context.ChangeTracker.Clear();

        Assert.Equal(
            [first.Id],
            await database.Context.Set<Draught>().Select(static f => EF.Property<TapId>(f, "TapId")).ToListAsync(Token));
    }

    private static string[] Lines(string script) =>
        [.. script.Split('\n').Select(static l => l.Trim().TrimEnd(',')).Where(static l => l.Length > 0).Order(StringComparer.Ordinal)];

    private static Hand.HandCountedContext HandOn(
        Func<DbContextOptionsBuilder<Hand.HandCountedContext>, DbContextOptionsBuilder<Hand.HandCountedContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<Hand.HandCountedContext>()).Options);

    private static CountedContext CountedOn(
        Func<DbContextOptionsBuilder<CountedContext>, DbContextOptionsBuilder<CountedContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<CountedContext>()).Options);
}
