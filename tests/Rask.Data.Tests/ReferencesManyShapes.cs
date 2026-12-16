using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.Linked;

// Linked into Rask.Providers.E2E.Tests as well, so the move from a link child to a ReferencesMany is compared on every
// provider. The targets are shared with the hand-written model (HandLinkedShapes); each owner is a type of its own, and
// both are mapped to one table, so the two models name the same tables, keys and constraints.

/// <summary>A fuel card's id: typed over an int, as Eszaf's are.</summary>
public readonly partial record struct FuelCardId(int Value);

/// <summary>A fuel card a watchlist names.</summary>
public sealed class FuelCard : Aggregate<FuelCardId>
{
    public const string InUse = "The fuel card cannot be deleted: a watchlist refers to it. Delete or change that watchlist first.";

    private FuelCard() { }

    public string Name { get; private set; } = "";

    public static FuelCard Named(string name) => new() { Name = name };
}

/// <summary>A watchlist holding two sets of cards' ids: the ones it shows, and the ones it keeps aside.</summary>
public sealed partial class Watchlist : Aggregate<int>
{
    private Watchlist() { }

    public string Title { get; private set; } = "";

    public ReferencesMany<FuelCard> Cards { get; } = [];

    public ReferencesMany<FuelCard> Spares { get; } = [];

    public static Watchlist Titled(string title) => new() { Title = title };

    public bool Watch(FuelCardId card) => Cards.Add(card);

    public bool Unwatch(FuelCardId card) => Cards.Remove(card);

    public void Cover(IEnumerable<FuelCardId> cards) => Cards.Set(cards);

    public void Spare(FuelCardId card) => Spares.Add(card);

    public bool Refer(References<FuelCard> card) => Cards.Add(card);
}

/// <summary>A land a category is claimed in.</summary>
public sealed class Land : Aggregate<int>
{
    public string Name { get; private set; } = "";
}

/// <summary>A levy category whose set keeps the table and the owner column an older schema named.</summary>
public sealed partial class LevyCategory : Aggregate<int>
{
    public string Name { get; private set; } = "";

    public ReferencesMany<Land> Countries { get; } = [];
}

/// <summary>An add-on a kiosk can buy.</summary>
public sealed class Addon : Aggregate<int>
{
    public string Name { get; private set; } = "";
}

/// <summary>A kiosk whose set starts with the built-in kiosk's two add-ons.</summary>
public sealed partial class Kiosk : Aggregate<int>
{
    public string Name { get; private set; } = "";

    public ReferencesMany<Addon> Addons { get; } = [];
}

/// <summary>
///     The model with each set a <see cref="ReferencesMany{TTarget}" />. The tables are named here rather than in each
///     entity's <c>Configure</c>, which every registry-built context of the test assembly would run as well.
/// </summary>
public class LinkedContext(DbContextOptions options) : DbContext(options)
{
    public const string Schema = "rask_references_many";

    /// <summary>Whether the kiosk's set is seeded: a model compared with the hand-written one is, one that holds rows is not.</summary>
    protected virtual bool Seeds => true;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<FuelCard>().ToTable("FuelCards");
        var watchlist = modelBuilder.Entity<Watchlist>().ToTable("Watchlists");
        modelBuilder.Entity<Land>().ToTable("Lands");
        var category = modelBuilder.Entity<LevyCategory>().ToTable("LevyCategories");
        modelBuilder.Entity<Addon>().ToTable("Addons");
        var kiosk = modelBuilder.Entity<Kiosk>().ToTable("Kiosks");
        modelBuilder.ApplyRaskConventions();

        // After the conventions, where ModelRegistry runs an entity's Configure: they map the sets' tables.
        Configure(watchlist, category, kiosk, Seeds);
    }

    /// <summary>What the aggregates' <c>Configure</c> would say: the defaults restated, a table and a column renamed, a seed.</summary>
    public static void Configure(
        EntityTypeBuilder<Watchlist> watchlist, EntityTypeBuilder<LevyCategory> category, EntityTypeBuilder<Kiosk> kiosk, bool seeds)
    {
        ArgumentNullException.ThrowIfNull(watchlist);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(kiosk);

        watchlist.ReferencesMany(w => w.Spares).ToTable("WatchlistSpares");
        category.ReferencesMany(c => c.Countries).ToTable("CategoryCountries", ownerColumn: "ForeignTaxProductCategoryId");
        if (seeds)
        {
            kiosk.Seed(1, k => k.Addons, 26, 27);
        }
    }
}

/// <summary>The same model with no seed, for a database that holds rows: a seeded add-on would name a kiosk that is not there.</summary>
public sealed class LinkedRowsContext(DbContextOptions<LinkedRowsContext> options) : LinkedContext(options)
{
    protected override bool Seeds => false;
}
