using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tenant as the app numbered it.</summary>
public sealed class NumberedPartner
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A user as the app numbered it: of a tenant, or of none — the administrator.</summary>
public sealed class NumberedClerk
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public int? PartnerId { get; set; }
}

/// <summary>A tenant's row, keyed by a number of its own that stays one, naming its user and — with no foreign key — a reviewer.</summary>
public sealed class NumberedSlip
{
    public int Id { get; set; }

    public string Text { get; set; } = "";

    public int PartnerId { get; set; }

    public int ClerkId { get; set; }

    public int? ReviewerId { get; set; }
}

/// <summary>A tenant's module: the tenant is half of its key.</summary>
public sealed class NumberedGrant
{
    public int PartnerId { get; set; }

    public int Module { get; set; }
}

/// <summary>What an outbox message keeps of its tenant and user: Guids, a numbered one as <c>TenantNumber.ToGuid(n)</c>.</summary>
public sealed class Envelope
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public Guid? UserId { get; set; }
}

public sealed class GuidPartner
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";
}

public sealed class GuidClerk
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public Guid? PartnerId { get; set; }
}

public sealed class GuidSlip
{
    public int Id { get; set; }

    public string Text { get; set; } = "";

    public Guid PartnerId { get; set; }

    public Guid ClerkId { get; set; }

    public Guid? ReviewerId { get; set; }
}

public sealed class GuidGrant
{
    public Guid PartnerId { get; set; }

    public int Module { get; set; }
}

/// <summary>The app before: tenants and users numbered by the store, every reference to them a number.</summary>
public sealed class NumberedAppContext(DbContextOptions<NumberedAppContext> options) : DbContext(options)
{
    public const string Schema = "rask_numbers";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<NumberedPartner>(b => b.ToTable("Partners"));
        modelBuilder.Entity<NumberedClerk>(b =>
        {
            b.ToTable("Clerks");
            b.HasOne<NumberedPartner>().WithMany().HasForeignKey(c => c.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(c => new { c.PartnerId, c.Name }).IsUnique();
        });
        modelBuilder.Entity<NumberedSlip>(b =>
        {
            b.ToTable("Slips");
            b.HasOne<NumberedPartner>().WithMany().HasForeignKey(s => s.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<NumberedClerk>().WithMany().HasForeignKey(s => s.ClerkId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(s => s.ReviewerId);
        });
        modelBuilder.Entity<NumberedGrant>(b =>
        {
            b.ToTable("Grants");
            b.HasKey(g => new { g.PartnerId, g.Module });
            b.HasOne<NumberedPartner>().WithMany().HasForeignKey(g => g.PartnerId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Envelope>(b => b.ToTable("Envelopes"));
    }
}

/// <summary>
///     The app after: the tenant's and the user's keys are Guids, every reference to them follows, and the reviewer —
///     a number with no foreign key before — is a real reference now.
/// </summary>
public sealed class GuidAppContext(DbContextOptions<GuidAppContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : NumberedAppContext.Schema);
        modelBuilder.Entity<GuidPartner>(b =>
        {
            b.ToTable("Partners");
            b.Property(p => p.Id).ValueGeneratedNever();
        });
        modelBuilder.Entity<GuidClerk>(b =>
        {
            b.ToTable("Clerks");
            b.Property(c => c.Id).ValueGeneratedNever();
            b.HasOne<GuidPartner>().WithMany().HasForeignKey(c => c.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(c => new { c.PartnerId, c.Name }).IsUnique();
        });
        modelBuilder.Entity<GuidSlip>(b =>
        {
            b.ToTable("Slips");
            b.HasOne<GuidPartner>().WithMany().HasForeignKey(s => s.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<GuidClerk>().WithMany().HasForeignKey(s => s.ClerkId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<GuidClerk>().WithMany().HasForeignKey(s => s.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<GuidGrant>(b =>
        {
            b.ToTable("Grants");
            b.HasKey(g => new { g.PartnerId, g.Module });
            b.HasOne<GuidPartner>().WithMany().HasForeignKey(g => g.PartnerId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Envelope>(b => b.ToTable("Envelopes"));
    }
}

/// <summary>
///     An app's numbered tenants and users moved to Guid keys in place, on a real database, as the rehearsal of a production
///     move checks it: every row is still there, every reference names the same row by name, none points nowhere, the
///     reference that had no foreign key has one, and an outbox message written before the move names the same tenant and
///     user after it with nothing rewritten.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class NumbersToGuidsParityTests(ProviderLeg leg) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Recreate(db);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Every_row_keeps_its_references_and_each_number_n_becomes_the_guid_of_n()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        var numbers = await SeedAsync();
        var before = await ReadBeforeAsync();

        await MigrateAsync();

        await using var after = After();
        var partners = await after.Set<GuidPartner>().AsNoTracking().ToDictionaryAsync(static p => p.Id, static p => p.Name, Ct);
        var clerks = await after.Set<GuidClerk>().AsNoTracking().ToListAsync(Ct);
        var slips = await after.Set<GuidSlip>().AsNoTracking().ToListAsync(Ct);
        var grants = await after.Set<GuidGrant>().AsNoTracking().ToListAsync(Ct);
        var names = clerks.ToDictionary(static c => c.Id, static c => c.Name);
        Assert.Equal(numbers.Partners.Select(static p => (TenantNumber.ToGuid(p.Value), p.Key)).Order(), partners.Select(static p => (p.Key, p.Value)).Order(StringComparer.Ordinal));
        Assert.Equal(numbers.Clerks.Select(static c => (TenantNumber.ToGuid(c.Value), c.Key)).Order(), names.Select(static c => (c.Key, c.Value)).Order(StringComparer.Ordinal));
        Assert.Equal(before.Clerks, clerks.Select(c => (c.Name, c.PartnerId is { } p ? partners[p] : null)).Order(StringComparer.Ordinal));
        Assert.Equal(before.Slips, slips.Select(s => (s.Text, partners[s.PartnerId], names[s.ClerkId], s.ReviewerId is { } r ? names[r] : null)).Order(StringComparer.Ordinal));
        Assert.Equal(before.Grants, grants.Select(g => (partners[g.PartnerId], g.Module)).Order(StringComparer.Ordinal));
        Assert.Equal(numbers.Slips, slips.Select(static s => (s.Text, s.Id)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_outbox_message_written_before_the_move_names_the_same_tenant_and_user_after_it()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SeedAsync();

        await MigrateAsync();

        await using var after = After();
        var envelope = await after.Set<Envelope>().AsNoTracking().SingleAsync(Ct);
        var tenant = await after.Set<GuidPartner>().AsNoTracking().SingleAsync(p => p.Id == envelope.TenantId, Ct);
        var user = await after.Set<GuidClerk>().AsNoTracking().SingleAsync(c => c.Id == envelope.UserId, Ct);
        Assert.Equal(("acme", "ada"), (tenant.Name, user.Name));
    }

    [Fact]
    public async Task After_the_move_new_rows_take_guids_and_the_reviewer_that_had_no_key_is_checked()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        var numbers = await SeedAsync();
        await MigrateAsync();
        await using var after = After();
        var acme = TenantNumber.ToGuid(numbers.Partners["acme"]);
        var admin = TenantNumber.ToGuid(numbers.Clerks["admin"]);
        var initech = new GuidPartner { Id = Guid.CreateVersion7(), Name = "initech" };
        after.AddRange(
            initech,
            new GuidClerk { Id = Guid.CreateVersion7(), Name = "cy", PartnerId = initech.Id },
            new GuidSlip { Text = "by the administrator, reviewed by the administrator", PartnerId = acme, ClerkId = admin, ReviewerId = admin });
        await after.SaveChangesAsync(Ct);
        after.ChangeTracker.Clear();

        after.Add(new GuidSlip { Text = "reviewed by nobody there", PartnerId = acme, ClerkId = admin, ReviewerId = Guid.CreateVersion7() });
        var refused = await Record.ExceptionAsync(() => after.SaveChangesAsync(Ct));

        Assert.NotNull(refused);
        after.ChangeTracker.Clear();
        Assert.Equal(3, await after.Set<GuidPartner>().CountAsync(Ct));
        Assert.Equal(4, await after.Set<GuidSlip>().CountAsync(Ct));
    }

    private async Task<Seeded> SeedAsync()
    {
        await using var db = Before();
        var acme = new NumberedPartner { Name = "acme" };
        var globex = new NumberedPartner { Name = "globex" };
        db.AddRange(acme, globex);
        await db.SaveChangesAsync(Ct);
        var admin = new NumberedClerk { Name = "admin" };
        var ada = new NumberedClerk { Name = "ada", PartnerId = acme.Id };
        var bob = new NumberedClerk { Name = "bob", PartnerId = globex.Id };
        db.AddRange(admin, ada, bob);
        await db.SaveChangesAsync(Ct);
        var slips = new[]
        {
            new NumberedSlip { Text = "ada's", PartnerId = acme.Id, ClerkId = ada.Id, ReviewerId = admin.Id },
            new NumberedSlip { Text = "the administrator's", PartnerId = acme.Id, ClerkId = admin.Id },
            new NumberedSlip { Text = "bob's", PartnerId = globex.Id, ClerkId = bob.Id, ReviewerId = ada.Id },
        };
        db.AddRange(slips);
        db.AddRange(new NumberedGrant { PartnerId = acme.Id, Module = 7 }, new NumberedGrant { PartnerId = globex.Id, Module = 7 });
        db.Add(new Envelope { Id = Guid.CreateVersion7(), TenantId = TenantNumber.ToGuid(acme.Id), UserId = TenantNumber.ToGuid(ada.Id) });
        await db.SaveChangesAsync(Ct);
        return new Seeded(
            new Dictionary<string, int> { ["acme"] = acme.Id, ["globex"] = globex.Id },
            new Dictionary<string, int> { ["admin"] = admin.Id, ["ada"] = ada.Id, ["bob"] = bob.Id },
            [.. slips.Select(static s => (s.Text, s.Id)).Order()]);
    }

    private async Task<ReadBefore> ReadBeforeAsync()
    {
        await using var db = Before();
        var partners = await db.Set<NumberedPartner>().AsNoTracking().ToDictionaryAsync(static p => p.Id, static p => p.Name, Ct);
        var clerks = await db.Set<NumberedClerk>().AsNoTracking().ToListAsync(Ct);
        var names = clerks.ToDictionary(static c => c.Id, static c => c.Name);
        var slips = await db.Set<NumberedSlip>().AsNoTracking().ToListAsync(Ct);
        var grants = await db.Set<NumberedGrant>().AsNoTracking().ToListAsync(Ct);
        return new ReadBefore(
            [.. clerks.Select(c => (c.Name, c.PartnerId is { } p ? partners[p] : null)).Order()],
            [.. slips.Select(s => (s.Text, partners[s.PartnerId], names[s.ClerkId], s.ReviewerId is { } r ? names[r] : null)).Order()],
            [.. grants.Select(g => (partners[g.PartnerId], g.Module)).Order()]);
    }

    private async Task MigrateAsync()
    {
        await using var before = Before();
        await using var after = After();
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private NumberedAppContext Before() => leg.Open<NumberedAppContext>(static o => new NumberedAppContext(o));

    private GuidAppContext After() => leg.Open<GuidAppContext>(static o => new GuidAppContext(o));

    private sealed record Seeded(Dictionary<string, int> Partners, Dictionary<string, int> Clerks, List<(string Text, int Id)> Slips);

    private sealed record ReadBefore(
        List<(string Name, string? Partner)> Clerks,
        List<(string Text, string Partner, string Clerk, string? Reviewer)> Slips,
        List<(string Partner, int Module)> Grants);
}

public sealed class SqliteNumbersToGuidsParityTests() : NumbersToGuidsParityTests(ProviderLeg.Sqlite("numbers-to-guids"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerNumbersToGuidsParityTests() : NumbersToGuidsParityTests(ProviderLeg.SqlServer("rask_e2e_numbers_to_guids"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresNumbersToGuidsParityTests() : NumbersToGuidsParityTests(ProviderLeg.Postgres(NumberedAppContext.Schema));

/// <summary>The move as the differ writes it into a migration, without a server.</summary>
public sealed class NumbersToGuidsModelTests
{
    private const string SqlServerOffline = "Server=(local);Database=rask_model_only;Trusted_Connection=True";

    [Fact]
    public void The_migration_has_no_sql_of_its_own_marks_every_column_that_held_a_number_and_is_exclusive()
    {
        using var models = new TwoModels();

        var operations = models.Differences();

        Assert.Equal(
            ["Clerks.Id", "Clerks.PartnerId", "Grants.PartnerId", "Partners.Id", "Slips.ClerkId", "Slips.PartnerId", "Slips.ReviewerId"],
            operations.Where(NumbersToGuids.IsMarked).Cast<AlterColumnOperation>().Select(static a => a.Table + "." + a.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(operations, static o => o is SqlOperation);
        Assert.True(ExclusiveMigrations.IsExclusive(new Written(operations)));
    }

    [Fact]
    public void On_SQL_Server_each_column_moves_through_one_of_its_own_in_the_stored_layout()
    {
        using var models = new TwoModels();

        var sql = models.Script();

        Assert.Contains("[PartnerId_rask_guid] uniqueidentifier NULL", sql, StringComparison.Ordinal);
        Assert.Contains(
            SqlServerGuidOrder.StoredFromNative("CAST(0x0000000000000000 + CAST(CAST([Id] AS bigint) AS binary(8)) AS uniqueidentifier)"),
            sql,
            StringComparison.Ordinal);
        Assert.DoesNotContain("IDENTITY", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_break_in_the_reason_ends_no_comment()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");

        builder.Exclusive("prices move\nDROP TABLE Prices");

        var mark = Assert.IsType<SqlOperation>(Assert.Single(builder.Operations));
        Assert.Equal(ExclusiveMigrations.Prefix + ": prices move DROP TABLE Prices", mark.Sql);
        Assert.True(ExclusiveMigrations.IsExclusive(new Written(builder.Operations)));
    }

    // The two models on SQL Server, with no server: what the differ writes between them, and the SQL it becomes.
    private sealed class TwoModels : IDisposable
    {
        private readonly NumberedAppContext _numbered = ProviderLeg.Shaped<NumberedAppContext>(
            static o => o.UseRaskSqlServerAt(SqlServerOffline), static o => new NumberedAppContext(o));

        private readonly GuidAppContext _guids = ProviderLeg.Shaped<GuidAppContext>(
            static o => o.UseRaskSqlServerAt(SqlServerOffline), static o => new GuidAppContext(o));

        public void Dispose()
        {
            _numbered.Dispose();
            _guids.Dispose();
        }

        internal IReadOnlyList<MigrationOperation> Differences() =>
            _guids.GetService<IMigrationsModelDiffer>().GetDifferences(
                _numbered.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
                _guids.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        internal string Script() =>
            string.Join("\n", _guids.GetService<IMigrationsSqlGenerator>()
                .Generate(Differences(), _guids.GetService<IDesignTimeModel>().Model)
                .Select(static c => c.CommandText));
    }

    private sealed class Written(IReadOnlyList<MigrationOperation> operations) : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(operations);
    }
}
