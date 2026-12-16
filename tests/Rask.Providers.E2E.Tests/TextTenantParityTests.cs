using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>An agency's wherry: <c>public BelongsTo&lt;Agency&gt; Tenant { get; }</c>, its tenant keyed by a Guid's text, as TA's rows are.</summary>
public sealed class Wherry : Aggregate<Guid>
{
    private Wherry() { }

    public BelongsTo<Agency> Tenant { get; }

    public string Name { get; private set; } = "";

    public static Wherry Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;

    public static void Configure(EntityTypeBuilder<Wherry> builder)
    {
        builder.ToTable("wherries");
        builder.Property(wherry => wherry.Tenant).HasMaxLength(64);
    }
}

/// <summary>The wherries under Rask's conventions; the agencies themselves are not mapped, only the key each row keeps.</summary>
public sealed class WherryDbContext(DbContextOptions<WherryDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_text_tenant";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Wherry>(Wherry.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     On each provider, a tenant keyed by a <see cref="string" />: its rows are stamped with the Guid's lower-case text,
///     each tenant reads and saves only its own, and a row kept as the UPPER-case text is the provider's to compare —
///     read in its tenant where text compares case-insensitively (SQL Server's default collation), hidden where it does
///     not (SQLite and PostgreSQL, where Rask keeps the tenant column binary). Never another tenant's on any.
/// </summary>
/// <remarks>
///     The decision is pinned per provider rather than papered over: the filter compares the text as it is, so a row an
///     outside tool wrote in another casing is lower-cased once (<c>UPDATE t SET TenantId = LOWER(TenantId)</c>). The Guids
///     carry hex letters, so a casing slip shows.
/// </remarks>
public abstract class TextTenantParityTests(ProviderLeg leg, bool upperCaseTextIsRead) : ParityTests<WherryDbContext>(leg)
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    [Fact]
    public async Task A_row_is_stamped_with_the_lower_case_text_of_the_tenant_in_flight()
    {
        RequireServer();

        var id = await SaveAsync(Acme, "North");

        Assert.Equal("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11", await StoredTenantAsync(id));
    }

    [Fact]
    public async Task Each_tenant_reads_only_its_own_rows_and_finds_no_other_tenants_row_by_its_id()
    {
        RequireServer();
        var acmes = await SaveAsync(Acme, "North");
        await SaveAsync(Globex, "South");

        var acme = await ReadAsync(Acme);
        var globex = await ReadAsync(Globex);
        var crossed = await FindAsync(Globex, acmes);

        Assert.Equal(["North"], acme);
        Assert.Equal(["South"], globex);
        Assert.Null(crossed);
    }

    [Fact]
    public async Task A_row_loaded_in_one_tenant_is_refused_when_saved_in_another()
    {
        RequireServer();
        var id = await SaveAsync(Acme, "North");

        var refused = await Record.ExceptionAsync(() => RenameAsync(loadedIn: Acme, savedIn: Globex, id, "Taken"));

        var error = Assert.IsType<InvalidOperationException>(refused);
        Assert.Contains("belongs to the tenant it was loaded in", error.Message, StringComparison.Ordinal);
        Assert.Equal(["North"], await ReadAsync(Acme));
    }

    [Fact]
    public async Task A_row_kept_as_UPPER_case_text_is_read_in_its_tenant_only_where_the_provider_compares_text_case_insensitively()
    {
        RequireServer();
        await SaveAsync(Acme, "Shouting");
        await UpperCaseTheTenantsAsync();
        string[] expected = upperCaseTextIsRead ? ["Shouting"] : [];

        var acme = await ReadAsync(Acme);
        var globex = await ReadAsync(Globex);

        Assert.Equal(expected, acme);
        Assert.Empty(globex);
    }

    [Fact]
    public async Task Where_an_UPPER_case_row_is_read_in_its_tenant_it_is_saved_there_and_refused_in_another()
    {
        RequireServer();
        Assert.SkipUnless(upperCaseTextIsRead, "This provider does not read a row kept as UPPER-case text in its tenant.");
        var id = await SaveAsync(Acme, "Shouting");
        await UpperCaseTheTenantsAsync();

        var elsewhere = await Record.ExceptionAsync(() => RenameAsync(loadedIn: Acme, savedIn: Globex, id, "Taken"));
        await RenameAsync(loadedIn: Acme, savedIn: Acme, id, "Spoken");

        Assert.IsType<InvalidOperationException>(elsewhere);
        Assert.Equal(["Spoken"], await ReadAsync(Acme));
        Assert.Equal(Acme.ToString("D").ToUpperInvariant(), await StoredTenantAsync(id));
    }

    private protected override WherryDbContext Open() => Leg.Open<WherryDbContext>(static o => new WherryDbContext(o));

    private async Task<Guid> SaveAsync(Guid tenant, string name)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            var wherry = Wherry.Named(name);
            db.Add(wherry);
            await db.SaveChangesAsync(Ct);
            return wherry.Id;
        }
    }

    private async Task RenameAsync(Guid loadedIn, Guid savedIn, Guid id, string name)
    {
        await using var db = Open();
        Wherry wherry;
        using (TenantInFlight.Use(loadedIn))
        {
            wherry = await db.Set<Wherry>().SingleAsync(w => w.Id == id, Ct);
        }

        wherry.Rename(name);
        using (TenantInFlight.Use(savedIn))
        {
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<List<string>> ReadAsync(Guid tenant)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            return await db.Set<Wherry>().Select(static w => w.Name).ToListAsync(Ct);
        }
    }

    private async Task<Wherry?> FindAsync(Guid tenant, Guid id)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            return await db.Set<Wherry>().SingleOrDefaultAsync(w => w.Id == id, Ct);
        }
    }

    // What the column holds, past every filter: the text as it was written.
    private async Task<string?> StoredTenantAsync(Guid id)
    {
        await using var db = Open();
        using (TenantInFlight.Across())
        {
            return await db.Set<Wherry>().Where(w => w.Id == id).Select(static w => EF.Property<string?>(w, Columns.TenantId)).SingleAsync(Ct);
        }
    }

    // What an outside tool writes: every row's tenant as the Guid's UPPER-case text, straight to the table.
    private async Task UpperCaseTheTenantsAsync()
    {
        await using var db = Open();
        var table = db.Model.FindEntityType(typeof(Wherry))!;
        var sql = db.GetService<ISqlGenerationHelper>();
        var column = sql.DelimitIdentifier(table.FindProperty(Columns.TenantId)!.GetColumnName());
        var update = "UPDATE " + sql.DelimitIdentifier(table.GetTableName()!, table.GetSchema()) + " SET " + column + " = UPPER(" + column + ")";
        await db.Database.ExecuteSqlRawAsync(update, Ct);
    }
}

public sealed class SqliteTextTenantParityTests() : TextTenantParityTests(ProviderLeg.Sqlite("text-tenant"), upperCaseTextIsRead: false);

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTextTenantParityTests() : TextTenantParityTests(ProviderLeg.SqlServer("rask_e2e_text_tenant"), upperCaseTextIsRead: true);

[Collection(PostgresCollection.Name)]
public sealed class PostgresTextTenantParityTests() : TextTenantParityTests(ProviderLeg.Postgres(WherryDbContext.Schema), upperCaseTextIsRead: false);
