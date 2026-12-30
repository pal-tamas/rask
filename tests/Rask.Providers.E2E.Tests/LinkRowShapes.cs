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
public sealed class LampBefore : Aggregate<Guid>, IBelongsTo<HarbourBefore>
{
    public string Name { get; private set; } = "";
}

/// <summary>A mast and its lamps, each lamp on one mast: a row with an id of its own.</summary>
public sealed class MastBefore : Aggregate<Guid>, IBelongsTo<HarbourBefore>
{
    public HasMany<MastLampRow> Lamps { get; } = [];
}

/// <summary>A lamp on a mast. Its mapping is no Configure: the contexts of every entity would find two classes on one table.</summary>
public sealed class MastLampRow : Entity<Guid>
{
    public const string Taken = "The lamp hangs on another mast.";

    public Guid MastId { get; private set; }

    public Guid LampId { get; private set; }

    public static void AsItWas(EntityTypeBuilder<MastLampRow> b)
    {
        b.ToTable("MastLamp");
        b.Property(l => l.Id).HasColumnName("id").HasConversion<string>().HasColumnType("nvarchar(1000)");
        b.Property(l => l.MastId).HasColumnName("mastId");
        b.Property(l => l.LampId).HasColumnName("lampId");
        b.HasOne<LampBefore>().WithMany().HasForeignKey(l => l.LampId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(l => l.LampId).IsUnique().HasDatabaseName("MastLamp_one_mast").Refused(Taken);
    }
}

/// <summary>A round of lamps: rows keyed by the two ids, nothing more.</summary>
public sealed class NightRoundBefore : Aggregate<Guid>, IBelongsTo<HarbourBefore>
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
        b.HasOne<LampBefore>().WithMany().HasForeignKey(l => l.LampBeforeId).OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>The links as rows with a class.</summary>
public sealed class LinkRowContext(DbContextOptions<LinkRowContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        Links.LinkContext.Conventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsNpgsql() ? Links.LinkContext.Schema : null);
        modelBuilder.Entity<HarbourBefore>().ToTable("harbours");
        modelBuilder.Entity<LampBefore>().ToTable("lamps");
        modelBuilder.Entity<MastBefore>().ToTable("masts").HasMany(m => m.Lamps).WithOne().HasForeignKey(l => l.MastId);
        modelBuilder.Entity<NightRoundBefore>().ToTable("night_rounds").HasMany(r => r.Lamps).WithOne().HasForeignKey(l => l.NightRoundBeforeId);
        MastLampRow.AsItWas(modelBuilder.Entity<MastLampRow>());
        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<MastLampRow>().Property(l => l.Id).HasColumnType("varchar(1000)");
        }

        NightRoundLampRow.AsItWas(modelBuilder.Entity<NightRoundLampRow>());
        modelBuilder.ApplyRaskConventions(this);
    }
}
