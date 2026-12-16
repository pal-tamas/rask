using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.HandLinked;
using Rask.Data.Tests.Shapes.Linked;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>ReferencesMany</c> is the table a hand-written link child had: keyed owner first, a child's cascade to its owner,
///     a refusal of its target's delete, named <c>{Owner}{Property}</c> unless the owner's <c>Configure</c> says otherwise,
///     seeded as <c>HasData</c> was — and the move from that link child is no migration.
/// </summary>
public sealed class ReferencesManyMappingTests
{
    private const string Sqlite = "Data Source=:memory:";

    [Fact]
    public void On_sqlite_the_migration_differ_finds_nothing_between_a_link_child_and_a_ReferencesMany()
    {
        using var hand = new HandLinkedContext(OptionsLayout.LikeAddDbContext<HandLinkedContext>().UseSqlite(Sqlite).Options);
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, linked);

        Assert.Empty(forward);
        Assert.Empty(back);
    }

    [Fact]
    public void A_set_is_a_table_keyed_by_its_owner_then_its_target_with_no_column_on_the_owner()
    {
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var model = linked.GetService<IDesignTimeModel>().Model;
        var rows = Rows(model, "__CardsRow");
        var watchlist = model.FindEntityType(typeof(Watchlist))!;

        Assert.Equal("WatchlistCards", rows.GetTableName());
        Assert.Equal(["WatchlistId", "FuelCardId"], rows.FindPrimaryKey()!.Properties.Select(static p => p.Name));
        Assert.Null(watchlist.FindProperty(nameof(Watchlist.Cards)));
        Assert.Equal(typeof(FuelCardId), rows.FindProperty("FuelCardId")!.ClrType);
    }

    [Fact]
    public void The_owner_s_key_cascades_as_a_child_s_and_the_target_s_restricts()
    {
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var rows = Rows(linked.GetService<IDesignTimeModel>().Model, "__CardsRow");

        Assert.Equal(
            [("FuelCardId", DeleteBehavior.Restrict, true), ("WatchlistId", DeleteBehavior.Cascade, true)],
            rows.GetForeignKeys()
                .Select(static k => (k.Properties.Single().Name, k.DeleteBehavior, k.IsRequired))
                .OrderBy(static k => k.Name, StringComparer.Ordinal));
    }

    [Fact]
    public void Two_sets_of_one_target_on_one_owner_are_two_tables()
    {
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var model = linked.GetService<IDesignTimeModel>().Model;

        Assert.Equal(("WatchlistCards", "WatchlistSpares"), (Rows(model, "__CardsRow").GetTableName(), Rows(model, "__SparesRow").GetTableName()));
    }

    [Fact]
    public void ToTable_names_the_table_and_the_owner_s_column()
    {
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var rows = Rows(linked.GetService<IDesignTimeModel>().Model, "__CountriesRow");
        var table = StoreObjectIdentifier.Table("CategoryCountries");

        Assert.Equal("CategoryCountries", rows.GetTableName());
        Assert.Equal(
            ["ForeignTaxProductCategoryId", "LandId"],
            rows.FindPrimaryKey()!.Properties.Select(p => p.GetColumnName(table)));
    }

    [Fact]
    public void Seed_is_the_data_a_hand_written_HasData_was()
    {
        using var hand = new HandLinkedContext(OptionsLayout.LikeAddDbContext<HandLinkedContext>().UseSqlite(Sqlite).Options);
        using var linked = new LinkedContext(OptionsLayout.LikeAddDbContext<LinkedContext>().UseSqlite(Sqlite).Options);

        var seeded = Rows(linked.GetService<IDesignTimeModel>().Model, "__AddonsRow").GetSeedData();
        var written = hand.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(HandKioskAddon))!.GetSeedData();

        Assert.Equal(
            written.Select(static s => (s["KioskId"], s["AddonId"])),
            seeded.Select(static s => (s["KioskId"], s["AddonId"])));
    }

    [Fact]
    public void A_set_of_a_model_that_maps_no_target_is_left_out()
    {
        using var context = new OwnerOnlyContext(OptionsLayout.LikeAddDbContext<OwnerOnlyContext>().UseSqlite(Sqlite).Options);

        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.DoesNotContain(model.GetEntityTypes(), static t => t.ClrType.Name == "__CardsRow");
        Assert.Null(model.FindEntityType(typeof(Watchlist))!.FindProperty(nameof(Watchlist.Cards)));
    }

    [Fact]
    public void A_set_is_a_set_its_aggregate_writes_as_the_difference()
    {
        var watchlist = Watchlist.Titled("watched");
        FuelCardId a = new(1), b = new(2), c = new(3);

        var added = (watchlist.Watch(a), watchlist.Watch(a));
        watchlist.Cover([b, a, b, c]);
        var removed = (watchlist.Unwatch(c), watchlist.Unwatch(c));

        Assert.Equal((true, false), added);
        Assert.Equal((true, false), removed);
        Assert.Equal([a, b], watchlist.Cards.Select(static held => held.Id).OrderBy(static held => held.Value));
        Assert.True(watchlist.Cards.Contains(a));
        Assert.False(watchlist.Cards.Contains(c));
        Assert.Equal(2, watchlist.Cards.Count);
    }

    [Fact]
    public void An_id_that_names_no_row_is_refused_and_leaves_the_set_as_it_was()
    {
        var watchlist = Watchlist.Titled("watched");
        watchlist.Watch(new FuelCardId(1));

        var refused = Assert.Throws<ArgumentException>(() => watchlist.Refer(default));

        Assert.Contains("names no row", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, watchlist.Cards.Count);
    }

    private static IEntityType Rows(IModel model, string name) =>
        model.GetEntityTypes().Single(t => string.Equals(t.ClrType.Name, name, StringComparison.Ordinal));

    /// <summary>A model of the watchlist alone: its sets have no table to be.</summary>
    private sealed class OwnerOnlyContext(DbContextOptions<OwnerOnlyContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Watchlist>();
            modelBuilder.ApplyRaskConventions();
        }
    }
}
