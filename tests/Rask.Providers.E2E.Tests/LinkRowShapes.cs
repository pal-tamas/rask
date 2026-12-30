using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests.LinkRows;

// An app's links as it kept them, each a class of its own: Links holds the same
// tables with no class.

/// <summary>A harbour, the tenant of the shapes.</summary>
public sealed class HarbourBefore : Aggregate<Guid>
{
    public string Name { get; private set; } = "";
}

/// <summary>A lamp, kept under an id the app writes as text.</summary>
public sealed partial class LampBefore : Aggregate<LampBeforeId>, IBelongsTo<HarbourBefore>
{
    public string Name { get; private set; } = "";
}

/// <summary>A mast and its lamps, each lamp on one mast: a row with an id of its own.</summary>
public sealed partial class MastBefore : Aggregate<MastBeforeId>, IBelongsTo<HarbourBefore>
{
    public HasMany<MastLampRow> Lamps { get; } = [];
}

/// <summary>A lamp on a mast. Its mapping is no Configure: the contexts of every entity would find two classes on one table.</summary>
public sealed partial class MastLampRow : Entity<MastLampRowId>
{
    public const string Taken = "The lamp hangs on another mast.";

    public MastBeforeId MastBeforeId { get; private set; }

    public BelongsTo<LampBefore> Lamp { get; private set; }

    public static void AsItWas(EntityTypeBuilder<MastLampRow> b)
    {
        b.ToTable("MastLamp");
        b.Property(l => l.Id).HasColumnName("id");
        b.Property(l => l.MastBeforeId).HasColumnName("mastId");
        b.Property(l => l.Lamp).HasColumnName("lampId");
        b.HasIndex(l => l.MastBeforeId);
        b.HasIndex(l => l.Lamp).IsUnique().Refused(Taken);
    }
}

/// <summary>A round of lamps: rows keyed by the two ids, nothing more.</summary>
public sealed partial class NightRoundBefore : Aggregate<NightRoundBeforeId>, IBelongsTo<HarbourBefore>
{
    public HasMany<NightRoundLampRow> Lamps { get; } = [];
}

/// <summary>A lamp of a round.</summary>
public sealed partial class NightRoundLampRow : Entity<(NightRoundBefore, LampBefore)>
{
    public static void AsItWas(EntityTypeBuilder<NightRoundLampRow> b)
    {
        b.ToTable("night_round_lamps");
        b.Property(l => l.NightRoundBeforeId).HasColumnName("night_round_id");
        b.Property(l => l.LampBeforeId).HasColumnName("lamp_id");
        b.HasOne<LampBefore>().WithMany().HasForeignKey(l => l.LampBeforeId);
    }
}

/// <summary>A bollard, numbered by the database.</summary>
public sealed class NumberedBollardBefore : Aggregate<int>, IBelongsTo<HarbourBefore>
{
    public string Name { get; private set; } = "";
}

/// <summary>A boat of numbered ids, its bollards in rows numbered themselves and those it may use in rows of the two numbers.</summary>
public sealed class NumberedBoatBefore : Aggregate<int>, IBelongsTo<HarbourBefore>
{
    public HasMany<NumberedBoatBollardRow> Bollards { get; } = [];

    public HasMany<NumberedBoatSpareRow> Spares { get; } = [];

    public HasMany<BorrowedBollardRow> Borrowed { get; } = [];
}

/// <summary>A bollard a boat borrows: a row with a uuid of its own, stored as the server stores one.</summary>
public sealed class BorrowedBollardRow : Entity<Guid>
{
    public int BoatId { get; private set; }

    public int BollardId { get; private set; }

    public static void AsItWas(EntityTypeBuilder<BorrowedBollardRow> b)
    {
        b.ToTable("borrowed_bollards");
        b.Property(l => l.BoatId).HasColumnName("numbered_boat_id");
        b.Property(l => l.BollardId).HasColumnName("numbered_bollard_id");
        b.HasOne<NumberedBollardBefore>().WithMany().HasForeignKey(l => l.BollardId);
        b.HasIndex(l => l.BoatId);
    }
}

/// <summary>A bollard a boat is tied to.</summary>
public sealed class NumberedBoatBollardRow : Entity<int>
{
    public int BoatId { get; private set; }

    public int BollardId { get; private set; }

    public static void AsItWas(EntityTypeBuilder<NumberedBoatBollardRow> b)
    {
        b.ToTable("numbered_boat_bollards");
        b.Property(l => l.BoatId).HasColumnName("numbered_boat_id");
        b.Property(l => l.BollardId).HasColumnName("numbered_bollard_id");
        b.HasOne<NumberedBollardBefore>().WithMany().HasForeignKey(l => l.BollardId);
        b.HasIndex(l => l.BoatId);
    }
}

/// <summary>A bollard a boat may use.</summary>
public sealed partial class NumberedBoatSpareRow : Entity<(NumberedBoatBefore, NumberedBollardBefore)>
{
    public static void AsItWas(EntityTypeBuilder<NumberedBoatSpareRow> b)
    {
        b.ToTable("numbered_boat_spares");
        b.Property(l => l.NumberedBoatBeforeId).HasColumnName("numbered_boat_id");
        b.Property(l => l.NumberedBollardBeforeId).HasColumnName("numbered_bollard_id");
        b.HasOne<NumberedBollardBefore>().WithMany().HasForeignKey(l => l.NumberedBollardBeforeId);
    }
}

/// <summary>The links as rows with a class.</summary>
public class LinkRowContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    /// <summary>What the keys of the schema say of a delete, but a part's to its aggregate.</summary>
    protected virtual DeleteBehavior OfOthers => DeleteBehavior.NoAction;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        Links.LinkContext.Conventions(configurationBuilder, OfOthers);
        var text = Links.LinkContext.TextType(Database);
        configurationBuilder.Properties<LampBeforeId>().HaveColumnType(text);
        configurationBuilder.Properties<MastBeforeId>().HaveColumnType(text);
        configurationBuilder.Properties<MastLampRowId>().HaveColumnType(text);
        configurationBuilder.Properties<NightRoundBeforeId>().HaveColumnType(text);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsNpgsql() ? Links.LinkContext.Schema : null);
        modelBuilder.Entity<HarbourBefore>().ToTable("harbours");
        modelBuilder.Entity<LampBefore>().ToTable("lamps");
        modelBuilder.Entity<MastBefore>().ToTable("masts").HasMany(m => m.Lamps).WithOne().HasForeignKey(l => l.MastBeforeId);
        modelBuilder.Entity<NightRoundBefore>().ToTable("night_rounds").HasMany(r => r.Lamps).WithOne().HasForeignKey(l => l.NightRoundBeforeId);
        modelBuilder.Entity<NumberedBollardBefore>().ToTable("numbered_bollards");
        var boat = modelBuilder.Entity<NumberedBoatBefore>().ToTable("numbered_boats");
        boat.HasMany(m => m.Bollards).WithOne().HasForeignKey(l => l.BoatId);
        boat.HasMany(m => m.Spares).WithOne().HasForeignKey(l => l.NumberedBoatBeforeId);
        boat.HasMany(m => m.Borrowed).WithOne().HasForeignKey(l => l.BoatId);
        MastLampRow.AsItWas(modelBuilder.Entity<MastLampRow>());
        NightRoundLampRow.AsItWas(modelBuilder.Entity<NightRoundLampRow>());
        NumberedBoatBollardRow.AsItWas(modelBuilder.Entity<NumberedBoatBollardRow>());
        NumberedBoatSpareRow.AsItWas(modelBuilder.Entity<NumberedBoatSpareRow>());
        BorrowedBollardRow.AsItWas(modelBuilder.Entity<BorrowedBollardRow>());
        modelBuilder.ApplyRaskConventions(this);
        ModelBuilderExtensions.SettleTenancyThroughParents(modelBuilder, this);
    }
}

/// <summary>The same tables in a schema whose keys all say <c>RESTRICT</c>.</summary>
public sealed class RestrictedLinkRowContext(DbContextOptions<RestrictedLinkRowContext> options) : LinkRowContext(options)
{
    protected override DeleteBehavior OfOthers => DeleteBehavior.Restrict;
}
