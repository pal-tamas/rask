using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A tenant's gate keeper, whose table keeps its tenant in a required column: every row has one.</summary>
public sealed class Warden : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Warden() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Warden Named(string name) => new() { Name = name };

    public static void Configure(EntityTypeBuilder<Warden> builder) => builder.Property(w => w.TenantId).IsRequired();
}

/// <summary>
///     A row of no tenant — an app's administrator, a <see cref="Clerk" /> with no partner — is inserted inside
///     <c>Tenant.None()</c>: its nullable <c>TenantId</c> stays NULL. A required one is refused, and <c>Tenant.Across()</c>
///     still says which tenant a new row belongs to for nobody.
/// </summary>
public sealed class TenantlessRowTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_row_saved_inside_None_belongs_to_no_tenant_and_only_Across_reads_it()
    {
        await using var database = await StartDatabaseAsync();
        using (TenantInFlight.Use(Acme))
        {
            await Clerk.Named("kovacs").Save(cancellationToken: Cancel);
        }

        using (TenantInFlight.None())
        {
            await Clerk.Named("admin").Save(cancellationToken: Cancel);
        }

        using (TenantInFlight.Across())
        {
            Assert.Null(Assert.Single(await Clerk.Where(c => c.Username == "admin").Select(c => c.TenantId)));
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["kovacs"], await Clerk.Select(c => c.Username));
        }
    }

    [Fact]
    public async Task Create_inside_None_hands_back_a_row_of_no_tenant()
    {
        await using var database = await StartDatabaseAsync();

        Clerk created;
        using (TenantInFlight.None())
        {
            created = await Clerk.Create(Clerk.Named("root"), cancellationToken: Cancel);
        }

        Assert.Null(created.TenantId);
        using (TenantInFlight.Across())
        {
            Assert.Equal(["root"], await Clerk.Select(c => c.Username));
        }
    }

    [Fact]
    public async Task A_bulk_insert_inside_None_writes_rows_of_no_tenant()
    {
        await using var database = await StartDatabaseAsync();

        using (TenantInFlight.None())
        {
            await database.Context.BulkInsert([Vault.For("V-HOST")], o => o.SkipChangeTracking = true, Cancel);
        }

        using (TenantInFlight.Across())
        {
            Assert.Null(Assert.Single(await Vault.Where(v => v.Code == "V-HOST").Select(v => v.TenantId)));
        }
    }

    [Fact]
    public async Task A_required_TenantId_refuses_an_insert_inside_None()
    {
        await using var database = await StartDatabaseAsync();

        InvalidOperationException refused;
        using (TenantInFlight.None())
        {
            refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Warden.Named("gate").Save(cancellationToken: Cancel));
        }

        Assert.Contains("'Warden' is being inserted inside", refused.Message, StringComparison.Ordinal);
        Assert.Contains(".None(), which says it belongs to no tenant, and its TenantId is required.", refused.Message, StringComparison.Ordinal);
        using (TenantInFlight.Across())
        {
            Assert.Empty(await Warden.Select(w => w.Name));
        }
    }

    [Fact]
    public async Task A_required_TenantId_is_stamped_in_a_tenant_as_before()
    {
        await using var database = await StartDatabaseAsync();

        using (TenantInFlight.Use(Acme))
        {
            await Warden.Named("gate").Save(cancellationToken: Cancel);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal([(Guid?)Acme], await Warden.Select(w => w.TenantId));
        }
    }

    [Fact]
    public async Task An_insert_inside_Across_is_still_refused_and_a_nullable_table_is_pointed_at_None()
    {
        await using var database = await StartDatabaseAsync();

        InvalidOperationException nullable;
        InvalidOperationException required;
        using (TenantInFlight.Across())
        {
            nullable = await Assert.ThrowsAsync<InvalidOperationException>(() => Clerk.Named("admin").Save(cancellationToken: Cancel));
            required = await Assert.ThrowsAsync<InvalidOperationException>(() => Warden.Named("gate").Save(cancellationToken: Cancel));
        }

        Assert.Contains("'Clerk' is tenant-scoped and is being inserted inside", nullable.Message, StringComparison.Ordinal);
        Assert.Contains(".None() when the row belongs to no tenant, as an administrator does.", nullable.Message, StringComparison.Ordinal);
        Assert.EndsWith(".Use(id) around the insert.", required.Message, StringComparison.Ordinal);
        using (TenantInFlight.Across())
        {
            Assert.Empty(await Clerk.Select(c => c.Username));
        }
    }

    [Fact]
    public async Task A_read_inside_None_still_throws_after_a_row_of_no_tenant_was_saved_there()
    {
        await using var database = await StartDatabaseAsync();
        using var none = TenantInFlight.None();

        await Clerk.Named("admin").Save(cancellationToken: Cancel);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Clerk.Select(c => c.Username));
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
