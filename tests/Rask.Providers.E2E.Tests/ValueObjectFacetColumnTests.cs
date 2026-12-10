using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Rask.Providers.E2E.Tests;

/// <summary>A barge's name: its length said once, here.</summary>
public sealed partial record BargeName(string Value) : Text(Value, MaxLength: 100);

/// <summary>What a barge carries: its precision and scale said once, here.</summary>
public sealed partial record BargeLoad(decimal Value) : Number(Value, Min: 0, Precision: 18, Scale: 4);

/// <summary>A barge whose value objects size its columns: no HasMaxLength, no HasPrecision.</summary>
public sealed class Barge : Aggregate<Guid>
{
    private Barge() { }

    public BargeName Name { get; private set; }

    public BargeLoad Load { get; private set; }
}

/// <summary>The same name before the move: no length of its own.</summary>
public sealed partial record UnsizedBargeName(string Value) : Text(Value);

/// <summary>The same load before the move: no precision of its own.</summary>
public sealed partial record UnsizedBargeLoad(decimal Value) : Number(Value, Min: 0);

/// <summary>The barge as an app had it before RASK169's fix: the sizes said in Configure.</summary>
public sealed class ConfiguredBarge : Aggregate<Guid>
{
    private ConfiguredBarge() { }

    public UnsizedBargeName Name { get; private set; }

    public UnsizedBargeLoad Load { get; private set; }

#pragma warning disable RASK169 // the shape before the move is the point: the fix's result is Barge
    public static void Configure(EntityTypeBuilder<ConfiguredBarge> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Load).HasPrecision(18, 4);
    }
#pragma warning restore RASK169
}

/// <summary>A shipper's tax number: its column's length is its base's, said nowhere.</summary>
public sealed partial record ShipperTaxNumber(string Value) : TaxNumber(Value, Region: "HU");

/// <summary>A shipper, its tax number one column.</summary>
public sealed class Shipper : Aggregate<Guid>
{
    private Shipper() { }

    public ShipperTaxNumber TaxNumber { get; private set; }
}

/// <summary>The shipper alone.</summary>
public sealed class ShipperContext(DbContextOptions<ShipperContext> options) : BargeContext(options, typeof(Shipper));

/// <summary>A payee's account: its column's length is its base's, said nowhere.</summary>
public sealed partial record PayeeAccount(string Value) : Iban(Value, Region: "HU");

/// <summary>A payee, its bank account one column.</summary>
public sealed class Payee : Aggregate<Guid>
{
    private Payee() { }

    public PayeeAccount Account { get; private set; }
}

/// <summary>The payee alone.</summary>
public sealed class PayeeContext(DbContextOptions<PayeeContext> options) : BargeContext(options, typeof(Payee));

/// <summary>An app's context holding one of the two barges, in the one table both are stored in.</summary>
public abstract class BargeContext(DbContextOptions options, Type barge) : RaskDbContext(options)
{
    public const string Table = "barges";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        foreach (var other in modelBuilder.Model.GetEntityTypes()
                     .Where(e => !e.IsOwned() && e.ClrType != barge)
                     .Select(static e => e.ClrType)
                     .ToList())
        {
            modelBuilder.Ignore(other);
        }

        modelBuilder.Entity(barge).ToTable(Table);
    }
}

/// <summary>The barge sized by its value objects.</summary>
public sealed class SizedBargeContext(DbContextOptions<SizedBargeContext> options) : BargeContext(options, typeof(Barge));

/// <summary>The barge sized in Configure.</summary>
public sealed class ConfiguredBargeContext(DbContextOptions<ConfiguredBargeContext> options) : BargeContext(options, typeof(ConfiguredBarge));

/// <summary>
///     A value object states its length and precision once, and every column of it takes them: on each database the column
///     is what a HasMaxLength or HasPrecision in Configure made, so moving the size into the value object is no migration.
/// </summary>
/// <remarks>Proved without a server: a model and the migration differ need a provider but no connection.</remarks>
public sealed class ValueObjectFacetColumnTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    public static TheoryData<string, string, string> Columns => new()
    {
        { "SqlServer", "nvarchar(100)", "decimal(18,4)" },
        { "Postgres", "character varying(100)", "numeric(18,4)" },
        { "Sqlite", "TEXT", "TEXT" },
    };

    public static TheoryData<string> Providers => ["SqlServer", "Postgres", "Sqlite"];

    [Theory]
    [MemberData(nameof(Columns))]
    public void The_column_takes_the_length_and_precision_its_value_object_declares(string provider, string name, string load)
    {
        using var sized = Context<SizedBargeContext>(provider, static o => new SizedBargeContext(o));

        var columns = StoreTypes(sized);

        Assert.Equal(name, columns["name"]);
        Assert.Equal(load, columns["load"]);
    }

    [Theory]
    [InlineData("SqlServer", "nvarchar(16)")]
    [InlineData("Postgres", "character varying(16)")]
    [InlineData("Sqlite", "TEXT")]
    public void A_tax_number_column_is_16_characters_on_every_database(string provider, string storeType)
    {
        using var context = Context<ShipperContext>(provider, static o => new ShipperContext(o));

        var column = Model(context).Tables.Single(static t => t.Name == BargeContext.Table).Columns
            .Single(static c => c.PropertyMappings.Any(static m => m.Property.Name == nameof(Shipper.TaxNumber)));

        Assert.Equal(storeType, column.StoreType);
    }

    [Theory]
    [InlineData("SqlServer", "nvarchar(34)")]
    [InlineData("Postgres", "character varying(34)")]
    [InlineData("Sqlite", "TEXT")]
    public void An_iban_column_is_34_characters_on_every_database(string provider, string storeType)
    {
        using var context = Context<PayeeContext>(provider, static o => new PayeeContext(o));

        var column = Model(context).Tables.Single(static t => t.Name == BargeContext.Table).Columns
            .Single(static c => c.PropertyMappings.Any(static m => m.Property.Name == nameof(Payee.Account)));

        Assert.Equal(storeType, column.StoreType);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void Moving_the_sizes_from_configure_into_the_value_objects_is_no_migration(string provider)
    {
        using var configured = Context<ConfiguredBargeContext>(provider, static o => new ConfiguredBargeContext(o));
        using var sized = Context<SizedBargeContext>(provider, static o => new SizedBargeContext(o));

        var forward = sized.GetService<IMigrationsModelDiffer>().GetDifferences(Model(configured), Model(sized));
        var back = configured.GetService<IMigrationsModelDiffer>().GetDifferences(Model(sized), Model(configured));

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(StoreTypes(configured), StoreTypes(sized));
    }

    private static IRelationalModel Model(DbContext context) =>
        context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private static Dictionary<string, string> StoreTypes(DbContext context) =>
        Model(context).Tables.Single(static t => t.Name == BargeContext.Table).Columns
            .ToDictionary(static c => c.Name, static c => c.StoreType, StringComparer.Ordinal);

    private static TContext Context<TContext>(string provider, Func<DbContextOptions<TContext>, TContext> make)
        where TContext : DbContext =>
        make(provider switch
        {
            "SqlServer" => new DbContextOptionsBuilder<TContext>().UseRaskSqlServerAt(OfflineSqlServer).Options,
            "Postgres" => new DbContextOptionsBuilder<TContext>().UseRaskPostgresAt(OfflinePostgres).Options,
            _ => new DbContextOptionsBuilder<TContext>().UseRaskSqliteAt("Data Source=:memory:").Options,
        });
}
