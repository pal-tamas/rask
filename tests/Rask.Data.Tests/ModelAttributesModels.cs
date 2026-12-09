using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.ModelAttributes;

// One crate written twice (ModelAttributesTests): once in attributes on its members and class, once in Configure — the two
// must make the same tables, indexes, keys and sentences.

/// <summary>The sentences the two crates say.</summary>
public static class CrateTexts
{
    public const string LabelTaken = "Ilyen címkéjű rekesz már van.";

    public const string InUse = "A rekeszt még használják.";

    public const string NoTrolley = "Nincs ilyen kocsi.";

    /// <summary>What Configure writes for a [Unique] with no sentence: the neutral English the index carries.</summary>
    public const string Neutral = "This is already taken.";
}

/// <summary>A trolley crates stand on: a delete of one a crate still names is refused in a sentence of the two names.</summary>
[DisplayName("Kocsi")]
public sealed class Trolley : Aggregate<Guid>, IDeletable
{
    private Trolley() { } // EF materialization

    public string Name { get; private set; } = "";
}

/// <summary>The crate in attributes.</summary>
[DisplayName("Rekesz")]
[InUse(CrateTexts.InUse)]
public sealed class AttributedCrate : Aggregate<Guid>, IDeletable
{
    private AttributedCrate() { } // EF materialization

    [Unique]
    [Display(Name = "Név")]
    public string Name { get; private set; } = "";

    [Unique(CrateTexts.LabelTaken)]
    [Display(Name = "Címke")]
    public string Label { get; private set; } = "";

    [Unique]
    [Display(Name = "Vonalkód")]
    public string Barcode { get; private set; } = "";

    [Default(12)]
    public int Slots { get; private set; }

    [Unique]
    [Missing(CrateTexts.NoTrolley)]
    public BelongsTo<Trolley> Trolley { get; private set; }
}

/// <summary>The same crate in Configure.</summary>
[DisplayName("Rekesz")]
public sealed class ConfiguredCrate : Aggregate<Guid>, IDeletable
{
    private ConfiguredCrate() { } // EF materialization

    [Display(Name = "Név")]
    public string Name { get; private set; } = "";

    [Display(Name = "Címke")]
    public string Label { get; private set; } = "";

    [Display(Name = "Vonalkód")]
    public string Barcode { get; private set; } = "";

    public int Slots { get; private set; }

    public BelongsTo<Trolley> Trolley { get; private set; }

    public static void Configure(EntityTypeBuilder<ConfiguredCrate> builder)
    {
        builder.HasIndex(c => c.Name).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CrateTexts.Neutral);
        builder.HasIndex(c => c.Label).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CrateTexts.LabelTaken);
        builder.HasIndex(c => c.Barcode).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CrateTexts.Neutral);
        builder.HasIndex(c => c.Trolley).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CrateTexts.Neutral);
        builder.Default(c => c.Slots, 12);
        builder.Reference(c => c.Trolley).WhenMissing(CrateTexts.NoTrolley);
        builder.WhenReferenced(CrateTexts.InUse);
    }
}

/// <summary>A context mapping the trolley and ONE of the crates to the same table, with the given app-wide rules.</summary>
public sealed class CrateContext(DbContextOptions<CrateContext> options, Action<ModelBuilder> map, Action<ModelConfigurationBuilder>? rules)
    : DbContext(options)
{
    /// <summary>The trolley and the crate in attributes.</summary>
    public static CrateContext Attributed(Action<ModelConfigurationBuilder>? rules = null) =>
        Open(m => m.Entity<AttributedCrate>().ToTable("crates"), _ => { }, rules);

    /// <summary>The trolley and the crate in Configure.</summary>
    public static CrateContext Configured(Action<ModelConfigurationBuilder>? rules = null) =>
        Open(m => m.Entity<ConfiguredCrate>().ToTable("crates"), m => ConfiguredCrate.Configure(m.Entity<ConfiguredCrate>()), rules);

    /// <summary>The trolley alone.</summary>
    public static CrateContext Trolleys(Action<ModelConfigurationBuilder>? rules = null) => Open(_ => { }, _ => { }, rules);

    private static CrateContext Open(Action<ModelBuilder> map, Action<ModelBuilder> configure, Action<ModelConfigurationBuilder>? rules) =>
        new(OptionsLayout.LikeAddDbContext<CrateContext>()
                .UseSqlite("Data Source=:memory:")
                .ReplaceService<IModelCacheKeyFactory, EachContextItsOwnModel>()
                .Options,
            m =>
            {
                m.Entity<Trolley>();
                map(m);
                m.ApplyRaskConventions();
                configure(m);
            },
            rules);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ModelRegistry.ApplyConventions(configurationBuilder);
        rules?.Invoke(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => map(modelBuilder);
}
