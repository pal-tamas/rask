using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A tenant's delivery, as an existing app keeps it: a text key and a <see cref="Guid" /> tenant kept as text in a
///     column it names itself — the root of a three-level aggregate.
/// </summary>
public sealed class Shipment : Aggregate<string>, IBelongsTo<Agency>
{
    private readonly List<ShipmentPart> _parts = [];

    private Shipment() { }

    public Guid? TenantId { get; private set; }

    public string Reference { get; private set; } = "";

    public IReadOnlyList<ShipmentPart> Parts => _parts;

    public static Shipment Of(string id, params string[] parts)
    {
        var shipment = new Shipment { Id = id, Reference = id };
        shipment._parts.AddRange(parts.Select(part => ShipmentPart.Of(id + "/" + part)));
        return shipment;
    }

    public void Share(string part, string share) => _parts.Single(p => p.Id == Id + "/" + part).Share(share);

    public void Rename(string part, string note) => _parts.Single(p => p.Id == Id + "/" + part).Rename(note);

    public static void Configure(EntityTypeBuilder<Shipment> builder)
    {
        builder.ToTable("shipments");
        builder.Property(shipment => shipment.Id).HasMaxLength(64);
        builder.Property(shipment => shipment.TenantId).HasColumnName("tenantId").HasConversion<string>().HasMaxLength(64);
    }

    public new void Delete() => base.Delete();
}

/// <summary>A part of a shipment, holding the shares given out of it: the aggregate's child.</summary>
public sealed class ShipmentPart : Entity<string>
{
    private readonly List<ShipmentShare> _shares = [];

    private ShipmentPart() { }

    public string Note { get; private set; } = "";

    public IReadOnlyList<ShipmentShare> Shares => _shares;

    internal static ShipmentPart Of(string id) => new() { Id = id, Note = id };

    internal void Share(string share) => _shares.Add(ShipmentShare.Of(Id + "/" + share));

    internal void Rename(string note) => Note = note;

    public static void Configure(EntityTypeBuilder<ShipmentPart> builder)
    {
        builder.ToTable("shipment_parts");
        builder.Property(part => part.Id).HasMaxLength(64);
    }
}

/// <summary>A share of a part: the aggregate's grandchild, as a distribution is a delivery's.</summary>
public sealed class ShipmentShare : Entity<string>
{
    private ShipmentShare() { }

    internal static ShipmentShare Of(string id) => new() { Id = id };

    public static void Configure(EntityTypeBuilder<ShipmentShare> builder)
    {
        builder.ToTable("shipment_shares");
        builder.Property(share => share.Id).HasMaxLength(64);
    }
}

/// <summary>The shipments under Rask's conventions: every child keeps its root's tenant in a column of its own.</summary>
public class ShipmentDbContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_child_tenants";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Shipment>(Shipment.Configure);
        modelBuilder.Entity<ShipmentPart>(ShipmentPart.Configure);
        modelBuilder.Entity<ShipmentShare>(ShipmentShare.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>The same shipments as an app had them before Rask stamped its children: no tenant column below the root.</summary>
public sealed class ShipmentBeforeStampsDbContext(DbContextOptions<ShipmentBeforeStampsDbContext> options) : ShipmentDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ShipmentPart>().Ignore(Columns.TenantId);
        modelBuilder.Entity<ShipmentShare>().Ignore(Columns.TenantId);
    }
}

/// <summary>The shipments as this Rask maps them.</summary>
public sealed class StampedShipmentDbContext(DbContextOptions<StampedShipmentDbContext> options) : ShipmentDbContext(options);

/// <summary>
///     On each provider, an app's first migration after Rask gave every child its root's tenant in a column of its own:
///     the column is added and filled from the parent — a grandchild after its parent — without stopping the release
///     beside it, which goes on inserting children with none; and from then on every child Rask writes carries its
///     root's tenant, while each tenant still reads only its own.
/// </summary>
/// <remarks>
///     The suite's tables are made by the context of BEFORE the change, as the database is when the migration comes.
///     Every test writes rows for two tenants, so a fill or a stamp that took the wrong parent's tenant shows.
/// </remarks>
public abstract class ChildTenantStampParityTests(ProviderLeg leg) : ParityTests<ShipmentBeforeStampsDbContext>(leg)
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    [Fact]
    public async Task The_migration_adds_each_childs_column_and_fills_it_from_its_parent_a_grandchild_after_its_parent()
    {
        RequireServer();
        await SaveBeforeTheChangeAsync(Acme, "A", ("p1", ["s1", "s2"]), ("p2", ["s3"]));
        await SaveBeforeTheChangeAsync(Globex, "G", ("p1", ["s1"]));

        var operations = await MigrateAsync();

        Assert.Equal(["shipment_parts", "shipment_shares"], operations.OfType<AddColumnOperation>().Select(static a => a.Table).Order(StringComparer.Ordinal));
        Assert.All(operations.OfType<AddColumnOperation>(), static added => Assert.True(added.IsNullable));
        var fills = operations.OfType<SqlOperation>().Select(static o => o.Sql).ToList();
        Assert.Equal(2, fills.Count);
        Assert.Contains("ShipmentPart", fills[0], StringComparison.Ordinal);
        Assert.Contains("ShipmentShare", fills[1], StringComparison.Ordinal);
        Assert.DoesNotContain(fills, static fill => fill.StartsWith("-- rask:exclusive", StringComparison.Ordinal));
        Assert.Equal(new Dictionary<string, Guid?> { ["A/p1"] = Acme, ["A/p2"] = Acme, ["G/p1"] = Globex }, await StampsAsync<ShipmentPart>());
        Assert.Equal(
            new Dictionary<string, Guid?> { ["A/p1/s1"] = Acme, ["A/p1/s2"] = Acme, ["A/p2/s3"] = Acme, ["G/p1/s1"] = Globex },
            await StampsAsync<ShipmentShare>());
    }

    [Fact]
    public async Task The_release_before_goes_on_inserting_children_after_the_migration_and_the_next_save_stamps_them()
    {
        RequireServer();
        await MigrateAsync();

        await SaveBeforeTheChangeAsync(Acme, "A", ("p1", ["s1"]));
        var unstamped = await StampsAsync<ShipmentPart>();
        await ChangeAsync(Acme, "A", static shipment => shipment.Rename("p1", "renamed"));

        Assert.Equal(new Dictionary<string, Guid?> { ["A/p1"] = null }, unstamped);
        Assert.Equal(new Dictionary<string, Guid?> { ["A/p1"] = Acme }, await StampsAsync<ShipmentPart>());
        Assert.Equal(["A/p1"], await ReadAsync<ShipmentPart>(Acme));
        Assert.Empty(await ReadAsync<ShipmentPart>(Globex));
    }

    [Fact]
    public async Task Every_child_and_grandchild_rask_writes_carries_its_roots_tenant_and_each_tenant_reads_only_its_own()
    {
        RequireServer();
        await MigrateAsync();

        await SaveAsync(Acme, Shipment.Of("A", "p1", "p2"));
        await SaveAsync(Globex, Shipment.Of("G", "p1"));
        await ChangeAsync(Acme, "A", static shipment => shipment.Share("p1", "s1"));
        await ChangeAsync(Globex, "G", static shipment => shipment.Share("p1", "s1"));

        Assert.Equal(new Dictionary<string, Guid?> { ["A/p1"] = Acme, ["A/p2"] = Acme, ["G/p1"] = Globex }, await StampsAsync<ShipmentPart>());
        Assert.Equal(new Dictionary<string, Guid?> { ["A/p1/s1"] = Acme, ["G/p1/s1"] = Globex }, await StampsAsync<ShipmentShare>());
        Assert.Equal(["A/p1/s1"], await ReadAsync<ShipmentShare>(Acme));
        Assert.Equal(["G/p1/s1"], await ReadAsync<ShipmentShare>(Globex));
    }

    private protected override ShipmentBeforeStampsDbContext Open() => Leg.Open<ShipmentBeforeStampsDbContext>(static o => new ShipmentBeforeStampsDbContext(o));

    private StampedShipmentDbContext OpenStamped() => Leg.Open<StampedShipmentDbContext>(static o => new StampedShipmentDbContext(o));

    // The migration an app adds once it is on this Rask, from the model it had: what `rask db add` writes, applied.
    private async Task<IReadOnlyList<MigrationOperation>> MigrateAsync()
    {
        await using var before = Open();
        await using var after = OpenStamped();
        var target = after.GetService<IDesignTimeModel>().Model;
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(), target.GetRelationalModel());

        foreach (var command in after.GetService<IMigrationsSqlGenerator>().Generate(operations, target))
        {
            await after.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        }

        return operations;
    }

    // A shipment written by the release before the change, which maps no tenant column on its children.
    private async Task SaveBeforeTheChangeAsync(Guid tenant, string id, params (string Part, string[] Shares)[] parts)
    {
        var shipment = Shipment.Of(id, [.. parts.Select(static p => p.Part)]);
        foreach (var (part, shares) in parts)
        {
            foreach (var share in shares)
            {
                shipment.Share(part, share);
            }
        }

        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(shipment);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task SaveAsync(Guid tenant, Shipment shipment)
    {
        await using var db = OpenStamped();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(shipment);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task ChangeAsync(Guid tenant, string id, Action<Shipment> change)
    {
        await using var db = OpenStamped();
        using (TenantInFlight.Use(tenant))
        {
            var shipment = await db.Set<Shipment>().Include(h => h.Parts).ThenInclude(p => p.Shares).SingleAsync(h => h.Id == id, Ct);
            change(shipment);
            await db.SaveChangesAsync(Ct);
        }
    }

    // Every row's tenant column, across tenants: what the fill and the stamps wrote.
    private async Task<Dictionary<string, Guid?>> StampsAsync<T>()
        where T : Entity<string>
    {
        await using var db = OpenStamped();
        using (TenantInFlight.Across())
        {
            return await db.Set<T>()
                .Select(static row => new { row.Id, Tenant = EF.Property<Guid?>(row, Columns.TenantId) })
                .ToDictionaryAsync(static row => row.Id, static row => row.Tenant, Ct);
        }
    }

    // What a tenant reads of a child table on its own.
    private async Task<List<string>> ReadAsync<T>(Guid tenant)
        where T : Entity<string>
    {
        await using var db = OpenStamped();
        using (TenantInFlight.Use(tenant))
        {
            return await db.Set<T>().Select(static row => row.Id).OrderBy(static id => id).ToListAsync(Ct);
        }
    }
}

public sealed class SqliteChildTenantStampParityTests() : ChildTenantStampParityTests(ProviderLeg.Sqlite("child-tenants"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerChildTenantStampParityTests() : ChildTenantStampParityTests(ProviderLeg.SqlServer("rask_e2e_child_tenants"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresChildTenantStampParityTests() : ChildTenantStampParityTests(ProviderLeg.Postgres(ShipmentDbContext.Schema));
