using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.Linked;

namespace Rask.Data.Tests.Shapes.HandLinked;

// Linked into Rask.Providers.E2E.Tests as well: the hand-written side of the move to ReferencesMany (ReferencesManyShapes),
// each set a link child keyed by its owner's id and its target, as Eszaf wrote them.

/// <summary>A watchlist holding its cards as link children.</summary>
public sealed class HandWatchlist : Aggregate<int>
{
    public string Title { get; private set; } = "";

    public HasMany<HandWatchlistCard> Cards { get; } = [];

    public HasMany<HandWatchlistSpare> Spares { get; } = [];
}

/// <summary>A card a watchlist shows: a row keyed by the two ids, nothing more.</summary>
public sealed partial class HandWatchlistCard : Entity<(int WatchlistId, FuelCard)>
{
    public int WatchlistId { get; private set; }
}

/// <summary>A card a watchlist keeps aside: a second link to the same aggregate.</summary>
public sealed partial class HandWatchlistSpare : Entity<(int WatchlistId, FuelCard)>
{
    public int WatchlistId { get; private set; }
}

/// <summary>A levy category holding its lands as link children over a column of an older schema's name.</summary>
public sealed class HandLevyCategory : Aggregate<int>
{
    public string Name { get; private set; } = "";

    public HasMany<HandCategoryLand> Countries { get; } = [];
}

/// <summary>A land a category is claimed in: its category part a named one, as Eszaf's ForeignTaxCategoryCountry is.</summary>
public sealed partial class HandCategoryLand : Entity<(int ForeignTaxProductCategoryId, Land)>
{
    public int ForeignTaxProductCategoryId { get; private set; }
}

/// <summary>A kiosk holding its add-ons as link children.</summary>
public sealed class HandKiosk : Aggregate<int>
{
    public string Name { get; private set; } = "";

    public HasMany<HandKioskAddon> Addons { get; } = [];
}

/// <summary>An add-on a kiosk has bought, seeded by hand as Eszaf's TenantModule is.</summary>
public sealed partial class HandKioskAddon : Entity<(int KioskId, Addon)>
{
    public int KioskId { get; private set; }
}

/// <summary>The hand-written model: each set a link child of its own, configured as Eszaf configured them.</summary>
public sealed class HandLinkedContext(DbContextOptions<HandLinkedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(LinkedContext.Schema);
        }

        modelBuilder.Entity<FuelCard>().ToTable("FuelCards");
        modelBuilder.Entity<HandWatchlist>(b =>
        {
            b.ToTable("Watchlists");
            b.HasMany(w => w.Cards).WithOne().HasForeignKey(c => c.WatchlistId);
            b.HasMany(w => w.Spares).WithOne().HasForeignKey(c => c.WatchlistId);
        });
        modelBuilder.Entity<HandWatchlistCard>(b =>
        {
            b.ToTable("WatchlistCards");
            b.HasOne<FuelCard>().WithMany().HasForeignKey(c => c.FuelCardId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<HandWatchlistSpare>(b =>
        {
            b.ToTable("WatchlistSpares");
            b.HasOne<FuelCard>().WithMany().HasForeignKey(c => c.FuelCardId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Land>().ToTable("Lands");
        modelBuilder.Entity<HandLevyCategory>(b =>
        {
            b.ToTable("LevyCategories");
            b.HasMany(c => c.Countries).WithOne().HasForeignKey(r => r.ForeignTaxProductCategoryId);
        });
        modelBuilder.Entity<HandCategoryLand>(b =>
        {
            b.ToTable("CategoryCountries");
            b.HasOne<Land>().WithMany().HasForeignKey(r => r.LandId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Addon>().ToTable("Addons");
        modelBuilder.Entity<HandKiosk>(b =>
        {
            b.ToTable("Kiosks");
            b.HasMany(k => k.Addons).WithOne().HasForeignKey(a => a.KioskId);
        });
        modelBuilder.Entity<HandKioskAddon>(b =>
        {
            b.ToTable("KioskAddons");
            b.HasOne<Addon>().WithMany().HasForeignKey(r => r.AddonId).OnDelete(DeleteBehavior.Restrict);
            b.HasData(new { KioskId = 1, AddonId = 26 }, new { KioskId = 1, AddonId = 27 });
        });
        modelBuilder.ApplyRaskConventions();
    }
}
