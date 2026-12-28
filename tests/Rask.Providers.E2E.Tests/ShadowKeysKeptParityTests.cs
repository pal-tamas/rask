using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tenant keyed by a number, in a table of the model.</summary>
public sealed class Pontoon : Aggregate<int>
{
    private Pontoon() { }

    public string Name { get; private set; } = "";

    public static Pontoon Opened(string name) => new() { Name = name };
}

/// <summary>A pontoon's cargo, holding its items: neither declares the tenant it belongs to.</summary>
public sealed class Cargo : Aggregate<Guid>, IBelongsTo<Pontoon>
{
    private readonly List<CargoItem> _items = [];

    private Cargo() { }

    public string Name { get; private set; } = "";

    public IReadOnlyList<CargoItem> Items => _items;

    public static Cargo Of(string name, params string[] items)
    {
        var cargo = new Cargo { Name = name };
        cargo._items.AddRange(items.Select(CargoItem.Of));
        return cargo;
    }

    public void Rename(string name) => Name = name;

    public void Relabel(string from, string to) => _items.Single(i => i.Label == from).Relabel(to);

    public void Add(string label) => _items.Add(CargoItem.Of(label));
}

/// <summary>An item of a cargo.</summary>
public sealed class CargoItem : Entity<Guid>
{
    private CargoItem() { }

    public string Label { get; private set; } = "";

    internal static CargoItem Of(string label) => new() { Label = label };

    internal void Relabel(string label) => Label = label;
}

/// <summary>
///     The cargoes of an app whose tables the classes do not tell all of: an item's tenant is a foreign key to the pontoons, as
///     is the pontoon that inspected it, and it keeps a stamp of its origin — each a column no class declares.
/// </summary>
public sealed class CargoDbContext(DbContextOptions<CargoDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_shadow_keys";
    public const string InspectedAt = "InspectedAtId";
    public const string Origin = "Origin";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Pontoon>();
        modelBuilder.Entity<Cargo>();
        modelBuilder.Entity<CargoItem>();
        modelBuilder.ApplyRaskConventions(this);

        var item = modelBuilder.Entity<CargoItem>();
        item.Property<int?>(InspectedAt);
        item.Property<string>(Origin).HasMaxLength(40);
        item.HasOne<Pontoon>().WithMany().HasForeignKey(Columns.TenantId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<Pontoon>().WithMany().HasForeignKey(InspectedAt).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
///     An aggregate loaded by itself (<c>Find</c>), changed and saved keeps every column its classes do not declare, on each
///     provider: a tenant that is a foreign key of the model, another foreign key, a plain column — and still belongs to the
///     tenant it was loaded in.
/// </summary>
public abstract class ShadowKeysKeptParityTests(ProviderLeg leg) : ParityTests<CargoDbContext>(leg)
{
    private protected override CargoDbContext Open() => Leg.Open<CargoDbContext>(o => new CargoDbContext(o));

    [Fact]
    public async Task A_found_cargo_whose_item_is_changed_is_saved_with_its_tenant_and_every_other_undeclared_column()
    {
        RequireServer();

        var (tenant, stored) = await OnTheSurface(async () =>
        {
            var (acme, id) = await Loaded();
            using var inAcme = TenantInFlight.Use(acme);
            var cargo = await Cargo.Find(id, Ct);

            cargo.Relabel("nails", "screws");
            await cargo.Save(cancellationToken: Ct);

            return (acme, await StoredAsync(id));
        });

        Assert.Equal([("screws", tenant, tenant, "Szeged")], stored);
    }

    [Fact]
    public async Task A_found_cargo_given_another_item_keeps_the_columns_of_the_one_it_had()
    {
        RequireServer();

        var (tenant, stored) = await OnTheSurface(async () =>
        {
            var (acme, id) = await Loaded();
            using var inAcme = TenantInFlight.Use(acme);
            var cargo = await Cargo.Find(id, Ct);

            cargo.Rename("renamed");
            cargo.Add("bolts");
            await cargo.Save(cancellationToken: Ct);

            return (acme, await StoredAsync(id));
        });

        Assert.Equal([("bolts", tenant, null, null), ("nails", tenant, tenant, "Szeged")], stored);
    }

    [Fact]
    public async Task A_cargo_staged_on_a_context_that_never_saved_keeps_them_at_its_next_save()
    {
        RequireServer();

        var (tenant, stored) = await OnTheSurface(async () =>
        {
            var (acme, id) = await Loaded();
            using var inAcme = TenantInFlight.Use(acme);
            var cargo = await Cargo.Find(id, Ct);
            cargo.Relabel("nails", "screws");
            await using (var abandoned = Open())
            {
                await cargo.Save(abandoned, Ct);
            }

            await cargo.Save(cancellationToken: Ct);

            return (acme, await StoredAsync(id));
        });

        Assert.Equal([("screws", tenant, tenant, "Szeged")], stored);
    }

    [Fact]
    public async Task A_cargo_found_in_one_tenant_is_still_refused_in_another()
    {
        RequireServer();

        var (refused, stored) = await OnTheSurface(async () =>
        {
            var (acme, id) = await Loaded();
            var globex = Pontoon.Opened("Globex");
            await globex.Save(cancellationToken: Ct);
            Cargo cargo;
            using (TenantInFlight.Use(acme))
            {
                cargo = await Cargo.Find(id, Ct);
            }

            cargo.Relabel("nails", "smuggled");
            using (TenantInFlight.Use(globex.Id))
            {
                return (await Record.ExceptionAsync(() => cargo.Save(cancellationToken: Ct)), await StoredAsync(id));
            }
        });

        Assert.IsType<InvalidOperationException>(refused);
        Assert.Equal("nails", Assert.Single(stored).Label);
    }

    // A cargo of one item, inspected at its own pontoon and come from Szeged.
    private async Task<(int Tenant, Guid Id)> Loaded()
    {
        var acme = Pontoon.Opened("Acme");
        await acme.Save(cancellationToken: Ct);
        var cargo = Cargo.Of("C-1", "nails");
        using (TenantInFlight.Use(acme.Id))
        {
            await cargo.Save(cancellationToken: Ct);
            await using var db = Open();
            var item = (await db.Set<Cargo>().Include(c => c.Items).SingleAsync(Ct)).Items[0];
            db.Entry(item).Property(CargoDbContext.InspectedAt).CurrentValue = acme.Id;
            db.Entry(item).Property(CargoDbContext.Origin).CurrentValue = "Szeged";
            await db.SaveChangesAsync(Ct);
        }

        return (acme.Id, cargo.Id);
    }

    private async Task<List<(string Label, int? Tenant, int? InspectedAt, string? Origin)>> StoredAsync(Guid id)
    {
        using var across = TenantInFlight.Across();
        await using var db = Open();
        var items = (await db.Set<Cargo>().AsTracking().Include(c => c.Items).SingleAsync(c => c.Id == id, Ct)).Items;
        return [.. items.OrderBy(static i => i.Label, StringComparer.Ordinal).Select(i => (
            i.Label,
            (int?)db.Entry(i).Property(Columns.TenantId).CurrentValue,
            (int?)db.Entry(i).Property(CargoDbContext.InspectedAt).CurrentValue,
            (string?)db.Entry(i).Property(CargoDbContext.Origin).CurrentValue))];
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteShadowKeysKeptParityTests() : ShadowKeysKeptParityTests(ProviderLeg.Sqlite("shadow-keys"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerShadowKeysKeptParityTests() : ShadowKeysKeptParityTests(ProviderLeg.SqlServer("rask_e2e_shadow_keys"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresShadowKeysKeptParityTests() : ShadowKeysKeptParityTests(ProviderLeg.Postgres(CargoDbContext.Schema));
