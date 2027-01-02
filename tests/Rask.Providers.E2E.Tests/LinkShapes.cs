using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests.Links;

// LinkRows with no class for a link, over the very same tables.

/// <summary>A harbour, the tenant of the shapes.</summary>
public sealed class Harbour : Aggregate<Guid>
{
    public string Name { get; private set; } = "";
}

/// <summary>A lamp, which knows the one mast it hangs on.</summary>
public sealed partial class Lamp : Aggregate<LampId>, IBelongsTo<Harbour>
{
    public string Name { get; private set; } = "";

    public HasOne<Mast> Mast { get; }

    public static Task<Lamp> Create(string name) => Create<Lamp>(() => new Lamp { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A mast and its lamps, each lamp on one mast, over rows with an id of their own.</summary>
public sealed partial class Mast : Aggregate<MastId>, IBelongsTo<Harbour>
{
    public BelongsToOneOrMany<Lamp> Lamps { get; } = [];

    public static Task<Mast> Create(CreateRequest r) => Create<Mast>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public void Darken() => Lamps.Clear();

    public static void Configure(EntityTypeBuilder<Mast> b) =>
        b.Reference(m => m.Lamps).ToTable("MastLamp", "mastId", "lampId").KeepsRowId().Unique(LinkRows.MastLampRow.Taken).OnDelete("The lamp hangs on a mast.");
}

/// <summary>A round of lamps, over rows keyed by the two ids.</summary>
public sealed partial class NightRound : Aggregate<NightRoundId>, IBelongsTo<Harbour>
{
    public BelongsToMany<Lamp> Lamps { get; } = [];

    public static Task<NightRound> Create(CreateRequest r) => Create<NightRound>(r);

    public static void Configure(EntityTypeBuilder<NightRound> b) => b.Reference(r => r.Lamps).ClearsOnDelete();
}

/// <summary>A bollard, numbered by the database.</summary>
public sealed partial class NumberedBollard : Aggregate<int>, IBelongsTo<Harbour>
{
    public string Name { get; private set; } = "";

    public static Task<NumberedBollard> Create(string name) => Create<NumberedBollard>(() => new NumberedBollard { Name = name });
}

/// <summary>A boat of numbered ids: its bollards over rows numbered themselves, those it may use over rows of the two
/// numbers, and those it borrows over rows with a uuid.</summary>
public sealed partial class NumberedBoat : Aggregate<int>, IBelongsTo<Harbour>
{
    public BelongsToMany<NumberedBollard> Bollards { get; } = [];

    public BelongsToMany<NumberedBollard> Spares { get; } = [];

    public BelongsToMany<NumberedBollard> Borrowed { get; } = [];

    public static Task<NumberedBoat> Create(CreateRequest r) => Create<NumberedBoat>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public static void Configure(EntityTypeBuilder<NumberedBoat> b)
    {
        b.Reference(r => r.Bollards).KeepsRowId();
        b.Reference(r => r.Borrowed).ToTable("borrowed_bollards").KeepsRowId<Guid>();
    }
}

/// <summary>The same tables, held by references alone.</summary>
public class LinkContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_links";

    /// <summary>The column every typed id of the app is kept in: text, on each server.</summary>
    internal static string TextType(DatabaseFacade database) => database.IsNpgsql() ? "varchar(1000)" : "nvarchar(1000)";

    /// <summary>What the keys of the schema say of a delete, but a part's to its aggregate.</summary>
    protected virtual DeleteBehavior OfOthers => DeleteBehavior.NoAction;

    /// <summary>The names and the delete an app's schema was made with, before Rask.</summary>
    internal static void Conventions(ModelConfigurationBuilder configurationBuilder, DeleteBehavior others)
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
        configurationBuilder.DeleteBehavior(children: DeleteBehavior.ClientCascade, others: others);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        Conventions(configurationBuilder, OfOthers);
        var text = TextType(Database);
        configurationBuilder.Properties<LampId>().HaveColumnType(text);
        configurationBuilder.Properties<MastId>().HaveColumnType(text);
        configurationBuilder.Properties<NightRoundId>().HaveColumnType(text);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsNpgsql() ? Schema : null);
        BelongsToLinks.Share(modelBuilder);
        modelBuilder.Entity<Harbour>();
        modelBuilder.Entity<Lamp>();
        modelBuilder.Entity<Mast>();
        modelBuilder.Entity<NightRound>();
        modelBuilder.Entity<NumberedBollard>();
        modelBuilder.Entity<NumberedBoat>();
        modelBuilder.ApplyRaskConventions(this);
        Mast.Configure(modelBuilder.Entity<Mast>());
        NightRound.Configure(modelBuilder.Entity<NightRound>());
        NumberedBoat.Configure(modelBuilder.Entity<NumberedBoat>());
        ModelBuilderExtensions.SettleTenancyThroughParents(modelBuilder, this);
    }
}

/// <summary>The same tables in a schema whose keys all say <c>RESTRICT</c>.</summary>
public sealed class RestrictedLinkContext(DbContextOptions<RestrictedLinkContext> options) : LinkContext(options)
{
    protected override DeleteBehavior OfOthers => DeleteBehavior.Restrict;
}
