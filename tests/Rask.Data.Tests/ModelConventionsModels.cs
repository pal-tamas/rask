using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.ModelConventions;

// One crate written twice (ModelConventionsTests): its default once as the property's initializer, once as Configure's
// hand-written SQL — the two must make the same table, keys and defaults.

/// <summary>A trolley crates stand on: a delete of one a crate still names is refused in a sentence of the two names.</summary>
[DisplayName("Kocsi")]
public sealed class Trolley : Aggregate<Guid>
{
    private Trolley() { } // EF materialization

    public string Name { get; private set; } = "";

    public new void Delete() => base.Delete();
}

/// <summary>The crate whose slots start at 12, which is its column's default.</summary>
[DisplayName("Rekesz")]
public sealed class InitializedCrate : Aggregate<Guid>
{
    private InitializedCrate() { } // EF materialization

    [Display(Name = "Név")]
    public string Name { get; private set; } = "";

    public int Slots { get; private set; } = 12;

    public BelongsTo<Trolley> Trolley { get; private set; }

    public new void Delete() => base.Delete();
}

/// <summary>The same crate, its default in Configure's own SQL.</summary>
[DisplayName("Rekesz")]
public sealed class ConfiguredCrate : Aggregate<Guid>
{
    private ConfiguredCrate() { } // EF materialization

    [Display(Name = "Név")]
    public string Name { get; private set; } = "";

    public int Slots { get; private set; }

    public BelongsTo<Trolley> Trolley { get; private set; }

#pragma warning disable RASK177 // the hand-written SQL the initializer is compared with
    public static void Configure(EntityTypeBuilder<ConfiguredCrate> builder) =>
        builder.Property(c => c.Slots).HasDefaultValueSql("12").ValueGeneratedNever();
#pragma warning restore RASK177

    public new void Delete() => base.Delete();
}

/// <summary>A yard's capacity in litres: one value object, two yards' defaults.</summary>
public sealed partial record YardCapacity(int Value) : Integer(Value, Min: 1);

/// <summary>A yard: 10000 litres unless a row says otherwise, opened when the database writes it.</summary>
public sealed class PackageYard : Aggregate<Guid>
{
    private PackageYard() { } // EF materialization

    public YardCapacity Size { get; private set; } = YardCapacity.Create(10000);

    public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;

    public DateTimeOffset CountedAt { get; private set; } = Clock.Now;

    public bool Sealed { get; private set; }
}

/// <summary>A virtual yard: the same value object, 2000 litres.</summary>
public sealed class VirtualPackageYard : Aggregate<Guid>
{
    private VirtualPackageYard() { } // EF materialization

    public YardCapacity Size { get; private set; } = YardCapacity.Create(2000);
}

/// <summary>A context mapping the trolley and ONE of the crates to the same table, with the given app-wide rules.</summary>
public sealed class CrateContext(DbContextOptions<CrateContext> options, Action<ModelBuilder> map, Action<ModelConfigurationBuilder>? rules)
    : DbContext(options)
{
    /// <summary>The trolley and the crate whose initializer gives the default.</summary>
    public static CrateContext Initialized(Action<ModelConfigurationBuilder>? rules = null) =>
        Open(m => m.Entity<InitializedCrate>().ToTable("crates"), _ => { }, rules);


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
