using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests.Links;

// LinkRows with no class for a link, over the very same tables.

/// <summary>A harbour, the tenant of the shapes.</summary>
public sealed class Harbour : Aggregate<Guid>
{
    public string Name { get; private set; } = "";
}

/// <summary>A lamp.</summary>
public sealed partial class Lamp : Aggregate<Guid>, IBelongsTo<Harbour>
{
    public string Name { get; private set; } = "";

    public static Task<Lamp> Create(string name) => Create<Lamp>(() => new Lamp { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A mast and its lamps, each lamp on one mast, over rows with an id of their own.</summary>
public sealed partial class Mast : Aggregate<Guid>, IBelongsTo<Harbour>
{
    public BelongsToOneOrMany<Lamp> Lamps { get; } = [];

    public static Task<Mast> Create(CreateRequest r) => Create<Mast>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public void Darken() => Lamps.Clear();

    public static void Configure(EntityTypeBuilder<Mast> b) =>
        b.Reference(m => m.Lamps)
            .ToTable("MastLamp", "mastId", "lampId")
            .KeepsRowId("id", "nvarchar(1000)")
            .Unique(LinkRows.MastLampRow.Taken, "MastLamp_one_mast");
}

/// <summary>A round of lamps, over rows keyed by the two ids.</summary>
public sealed partial class NightRound : Aggregate<Guid>, IBelongsTo<Harbour>
{
    public BelongsToMany<Lamp> Lamps { get; } = [];

    public static Task<NightRound> Create(CreateRequest r) => Create<NightRound>(r);

    public static void Configure(EntityTypeBuilder<NightRound> b) => b.Reference(r => r.Lamps).ClearsOnDelete();
}

/// <summary>The same tables, held by references alone.</summary>
public sealed class LinkContext(DbContextOptions<LinkContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_links";

    /// <summary>The names and the delete an app's schema was made with, before Rask.</summary>
    internal static void Conventions(ModelConfigurationBuilder configurationBuilder)
    {
        ModelRegistry.ApplyConventions(configurationBuilder);
        configurationBuilder.ConstraintNames(static n => n.Kind switch
        {
            ConstraintKind.PrimaryKey => $"{n.Table}_pkey",
            ConstraintKind.ForeignKey => $"{n.Table}_{n.Columns[0]}_fkey",
            ConstraintKind.Unique => $"{n.Table}_{n.Joined}_key",
            ConstraintKind.Index => $"{n.Table}_{n.Joined}_idx",
            _ => null,
        });
        configurationBuilder.DeleteBehavior(children: DeleteBehavior.ClientCascade, others: DeleteBehavior.NoAction);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => Conventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsNpgsql() ? Schema : null);
        BelongsToLinks.Share(modelBuilder);
        modelBuilder.Entity<Harbour>();
        modelBuilder.Entity<Lamp>();
        modelBuilder.Entity<Mast>();
        modelBuilder.Entity<NightRound>();
        modelBuilder.ApplyRaskConventions(this);
        Mast.Configure(modelBuilder.Entity<Mast>());
        NightRound.Configure(modelBuilder.Entity<NightRound>());
        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<Mast>().Reference(m => m.Lamps).KeepsRowId("id", "varchar(1000)");
        }

        ModelBuilderExtensions.SettleTenancyThroughParents(modelBuilder, this);
    }
}
