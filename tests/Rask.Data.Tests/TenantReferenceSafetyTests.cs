using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A tenant's turnstile: <c>public BelongsTo&lt;GuidShop&gt; Tenant { get; }</c>, which Rask writes.</summary>
public sealed class Turnstile : Aggregate<Guid>
{
    private Turnstile() { }

    public BelongsTo<GuidShop> Tenant { get; }

    public string Label { get; private set; } = "";

    public static Turnstile Labelled(string label) => new() { Label = label };

    public void Relabel(string label) => Label = label;

    public static void Configure(EntityTypeBuilder<Turnstile> builder) => builder.ToTable("Turnstiles");
}

/// <summary>
///     A tenant's tollgate, its tenant keyed by a <see cref="string" /> holding a <see cref="Guid" />, as TA's tenant is:
///     the column keeps the Guid's text.
/// </summary>
public sealed class Tollgate : Aggregate<string>
{
    private Tollgate() { }

    public BelongsTo<TextShop> Tenant { get; }

    public string Name { get; private set; } = "";

    public static Tollgate Named(string key, string name) => new() { Id = key, Name = name };

    public void Rename(string name) => Name = name;

    public static void Configure(EntityTypeBuilder<Tollgate> builder) => builder.ToTable("Tollgates");
}

/// <summary>
///     The <c>Tenant</c> reference keeps a row in its tenant: stamped from the tenant in flight, never written by anyone
///     else, never read or saved from another tenant — for a tenant keyed by a <see cref="Guid" /> and for one keyed by
///     the <see cref="Guid" />'s text.
/// </summary>
/// <remarks>
///     Every isolation test writes rows for TWO tenants, so a filter or a guard that compared nothing — or the wrong
///     thing — lets the other tenant's row through and fails it. The Guids carry hex letters, so a casing slip shows.
/// </remarks>
public sealed class TenantReferenceSafetyTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public void The_Tenant_reference_has_no_setter_so_nothing_outside_Rask_can_write_a_rows_tenant()
    {
        var properties = new[] { typeof(Turnstile).GetProperty(nameof(Turnstile.Tenant))!, typeof(Tollgate).GetProperty(nameof(Tollgate.Tenant))! };

        var setters = properties.Select(static p => p.GetSetMethod(nonPublic: true)).ToList();

        Assert.All(setters, static s => Assert.Null(s));
        Assert.All(properties, static p => Assert.False(p.CanWrite));
    }

    [Fact]
    public async Task A_new_rows_Tenant_is_stamped_from_the_tenant_in_flight_and_reads_back_as_that_tenant()
    {
        await using var database = await StartDatabaseAsync();
        var turnstile = Turnstile.Labelled("North");

        using (TenantInFlight.Use(Acme))
        {
            await turnstile.Save(cancellationToken: Token);
        }
        database.Context.ChangeTracker.Clear();
        Turnstile reloaded;
        using (TenantInFlight.Use(Acme))
        {
            reloaded = await Turnstile.Find(turnstile.Id, cancellationToken: Token);
        }

        Assert.Equal(Acme, turnstile.Tenant.Key);
        Assert.Equal(Acme, reloaded.Tenant.Key);
        Assert.Equal(Acme, (await database.Context.Database
            .SqlQuery<Guid>($"SELECT tenant_id AS Value FROM Turnstiles WHERE id = {turnstile.Id}")
            .ToListAsync(Token)).Single());
    }

    [Fact]
    public async Task A_row_of_one_tenant_is_neither_listed_nor_found_by_its_id_in_another()
    {
        await using var database = await StartDatabaseAsync();
        var acmes = await SaveTurnstileAsync(Acme, "North");
        await SaveTurnstileAsync(Globex, "South");

        List<string> listed;
        Turnstile? found;
        using (TenantInFlight.Use(Globex))
        {
            listed = await Turnstile.Select(t => t.Label);
            found = await Turnstile.FindOrDefault(acmes, cancellationToken: Token);
        }

        Assert.Equal(["South"], listed);
        Assert.Null(found);
    }

    [Fact]
    public async Task A_row_loaded_in_one_tenant_is_refused_when_saved_in_another()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveTurnstileAsync(Acme, "North");
        Turnstile loaded;
        using (TenantInFlight.Use(Acme))
        {
            loaded = await database.Context.Set<Turnstile>().SingleAsync(t => t.Id == id, Token);
        }

        loaded.Relabel("Taken");
        Exception? refused;
        using (TenantInFlight.Use(Globex))
        {
            refused = await Record.ExceptionAsync(() => database.Context.SaveChangesAsync(Token));
        }

        var error = Assert.IsType<InvalidOperationException>(refused);
        Assert.Contains("belongs to the tenant it was loaded in", error.Message, StringComparison.Ordinal);
        Assert.Equal("North", await StoredTextAsync(database, $"SELECT label AS Value FROM Turnstiles WHERE id = {id}"));
    }

    [Fact]
    public async Task A_string_tenants_row_is_stamped_with_the_lower_case_text_of_the_Guid_and_reads_back_as_it()
    {
        await using var database = await StartDatabaseAsync();

        await SaveTollgateAsync(Acme, "t-1", "North");
        database.Context.ChangeTracker.Clear();
        Tollgate reloaded;
        using (TenantInFlight.Use(Acme))
        {
            reloaded = await Tollgate.Find("t-1", cancellationToken: Token);
        }

        var stored = await StoredTollgateTenantAsync(database, "t-1");
        Assert.Equal("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11", stored);
        Assert.Equal(stored, reloaded.Tenant.Key);
    }

    [Fact]
    public async Task A_string_tenant_reads_only_its_own_rows_and_finds_no_other_tenants_row_by_its_key()
    {
        await using var database = await StartDatabaseAsync();
        await SaveTollgateAsync(Acme, "t-1", "North");
        await SaveTollgateAsync(Globex, "t-2", "South");

        List<string> acmes;
        List<string> globexes;
        Tollgate? crossed;
        using (TenantInFlight.Use(Acme))
        {
            acmes = await Tollgate.Select(t => t.Name);
        }

        using (TenantInFlight.Use(Globex))
        {
            globexes = await Tollgate.Select(t => t.Name);
            crossed = await Tollgate.FindOrDefault("t-1", cancellationToken: Token);
        }

        Assert.Equal(["North"], acmes);
        Assert.Equal(["South"], globexes);
        Assert.Null(crossed);
    }

    [Fact]
    public async Task A_string_tenants_row_loaded_in_one_tenant_is_refused_when_saved_in_another()
    {
        await using var database = await StartDatabaseAsync();
        await SaveTollgateAsync(Acme, "t-1", "North");
        Tollgate loaded;
        using (TenantInFlight.Use(Acme))
        {
            loaded = await database.Context.Set<Tollgate>().SingleAsync(t => t.Id == "t-1", Token);
        }

        loaded.Rename("Taken");
        Exception? refused;
        using (TenantInFlight.Use(Globex))
        {
            refused = await Record.ExceptionAsync(() => database.Context.SaveChangesAsync(Token));
        }

        var error = Assert.IsType<InvalidOperationException>(refused);
        Assert.Contains("belongs to the tenant it was loaded in", error.Message, StringComparison.Ordinal);
        Assert.Equal("North", await StoredTollgateNameAsync(database, "t-1"));
        Assert.Equal(Acme.ToString("D"), await StoredTollgateTenantAsync(database, "t-1"));
    }

    [Fact]
    public async Task On_SQLite_a_row_kept_as_UPPER_case_Guid_text_is_not_read_in_its_tenant_until_it_is_lower_cased()
    {
        await using var database = await StartDatabaseAsync();
        var upper = Acme.ToString("D").ToUpperInvariant();
        await database.Context.Database.ExecuteSqlAsync(
            $"INSERT INTO Tollgates (id, name, tenant_id, version) VALUES ('t-9', 'Shouting', {upper}, 1)", Token);

        List<string> before;
        List<string> after;
        using (TenantInFlight.Use(Acme))
        {
            before = await Tollgate.Select(t => t.Name);
        }
        await database.Context.Database.ExecuteSqlRawAsync("UPDATE Tollgates SET tenant_id = LOWER(tenant_id)", Token);
        using (TenantInFlight.Use(Acme))
        {
            after = await Tollgate.Select(t => t.Name);
        }

        Assert.Empty(before);
        Assert.Equal(["Shouting"], after);
    }

    [Fact]
    public async Task A_row_kept_as_UPPER_case_text_of_its_tenants_Guid_is_saved_in_that_tenant_and_refused_in_another()
    {
        await using var database = await StartDatabaseAsync();
        var upper = Acme.ToString("D").ToUpperInvariant();
        await database.Context.Database.ExecuteSqlAsync(
            $"INSERT INTO Tollgates (id, name, tenant_id, version) VALUES ('t-9', 'Shouting', {upper}, 1)", Token);
        Tollgate loaded;
        using (TenantInFlight.Across())
        {
            loaded = await database.Context.Set<Tollgate>().SingleAsync(t => t.Id == "t-9", Token);
        }

        loaded.Rename("Spoken");
        Exception? elsewhere;
        using (TenantInFlight.Use(Globex))
        {
            elsewhere = await Record.ExceptionAsync(() => database.Context.SaveChangesAsync(Token));
        }
        using (TenantInFlight.Use(Acme))
        {
            await database.Context.SaveChangesAsync(Token);
        }

        Assert.IsType<InvalidOperationException>(elsewhere);
        Assert.Equal("Spoken", await StoredTollgateNameAsync(database, "t-9"));
        Assert.Equal(upper, await StoredTollgateTenantAsync(database, "t-9"));
    }

    private static async Task<Guid> SaveTurnstileAsync(Guid tenant, string label)
    {
        using (TenantInFlight.Use(tenant))
        {
            var turnstile = Turnstile.Labelled(label);
            await turnstile.Save(cancellationToken: Token);
            return turnstile.Id;
        }
    }

    private static async Task SaveTollgateAsync(Guid tenant, string key, string name)
    {
        using (TenantInFlight.Use(tenant))
        {
            await Tollgate.Named(key, name).Save(cancellationToken: Token);
        }
    }

    // Straight to the table, past every filter and stamp: what the database holds, whoever is asking.
    private static Task<string?> StoredTollgateTenantAsync(TestDatabase database, string key) =>
        StoredTextAsync(database, $"SELECT tenant_id AS Value FROM Tollgates WHERE id = {key}");

    private static Task<string?> StoredTollgateNameAsync(TestDatabase database, string key) =>
        StoredTextAsync(database, $"SELECT name AS Value FROM Tollgates WHERE id = {key}");

    private static async Task<string?> StoredTextAsync(TestDatabase database, FormattableString sql) =>
        (await database.Context.Database.SqlQuery<string?>(sql).ToListAsync(Token)).Single();

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
