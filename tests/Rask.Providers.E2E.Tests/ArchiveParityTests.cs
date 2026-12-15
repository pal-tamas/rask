using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A crate in the store: archived once it is out of use, kept for the rows that still name it.</summary>
public sealed class Crate : Aggregate<Guid>
{
    private Crate() { } // EF materialization

    public Moment? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Label { get; private set; } = "";

    public static Crate Labelled(string label) => new() { Label = label };

    public void Relabel(string label) => Label = label;
}

public sealed class ArchiveDbContext(DbContextOptions<ArchiveDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_archive";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Crate>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     An archivable aggregate — <c>Moment? ArchivedAt</c>, <c>Archive()</c> / <c>Restore()</c> opened — on every provider: the archive stamps <c>ArchivedAt</c> in the database's own column, a list and a
///     picker leave the archived row out in the database's own <c>IS NULL</c>, the archived filter lists it alone, a write
///     to it is refused until its restore, and a walk passes it by.
/// </summary>
public abstract class ArchiveParityTests(ProviderLeg leg) : ParityTests<ArchiveDbContext>(leg)
{
    [Fact]
    public async Task An_archived_crate_is_stamped_left_out_of_the_list_and_the_picker_and_listed_by_the_archived_filter()
    {
        RequireServer();
        var (old, _) = await SeedAsync();
        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());

        await Crate.Archive(old, new RowVersion(1), Ct);
        var listed = await Crate.Select(c => c.Label);
        var archived = await Crate.Where(c => c.Label != "").Archived(true).Select(c => c.Label);
        var every = await Crate.Where(c => c.Label != "").WithArchived().Select(c => c.Label);
        var page = await Crate.ChoicePage(c => c.Label, "", 0, 10, picked: [old], cancellationToken: Ct);

        Assert.Equal(["NEW-002"], listed);
        Assert.Equal(["OLD-001"], archived);
        Assert.Equal(["NEW-002", "OLD-001"], every.Order(StringComparer.Ordinal));
        Assert.Equal(["NEW-002"], page.Rows.Select(r => r.Text));
        Assert.Equal(["OLD-001"], page.Picked.Select(r => r.Text));
        await using var db = Open();
        Assert.NotNull((await db.Set<Crate>().AsNoTracking().SingleAsync(c => c.Id == old, Ct)).ArchivedAt);
    }

    [Fact]
    public async Task A_write_to_an_archived_crate_is_refused_and_its_restore_takes_writes_again()
    {
        RequireServer();
        var (old, _) = await SeedAsync();
        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());
        await Crate.Archive(old, new RowVersion(1), Ct);

        var refused = await Assert.ThrowsAsync<Archived>(() => Crate.Relabel(old, new RowVersion(2), "XYZ-999", Ct));
        await Crate.Restore(old, new RowVersion(2), Ct);
        await Crate.Relabel(old, new RowVersion(3), "XYZ-999", Ct);

        Assert.NotNull(refused);
        await using var db = Open();
        var stored = await db.Set<Crate>().AsNoTracking().SingleAsync(c => c.Id == old, Ct);
        Assert.Equal("XYZ-999", stored.Label);
        Assert.Null(stored.ArchivedAt);
    }

    [Fact]
    public async Task A_walk_of_every_crate_passes_the_archived_one_by()
    {
        RequireServer();
        var (old, _) = await SeedAsync();
        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());
        await Crate.Archive(old, new RowVersion(1), Ct);

        await Crate.Where(c => c.Label != "").ForEach(c => c.Relabel(c.Label + "!"));

        await using var db = Open();
        var labels = await db.Set<Crate>().AsNoTracking().OrderBy(c => c.Label).Select(c => c.Label).ToListAsync(Ct);
        Assert.Equal(["NEW-002!", "OLD-001"], labels);
    }

    private protected override ArchiveDbContext Open() => Leg.Open<ArchiveDbContext>(o => new ArchiveDbContext(o));

    private static ClaimsPrincipal Administrator() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, Role.Admin.Name)], "Test"));

    // Both halves of the model surface on this leg, for this flow alone, as WalkParityTests binds them.
    private Binding Bind() => new(Db.Use(Open), ReadDb.Use(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o))));

    private async Task<(Guid Old, Guid New)> SeedAsync()
    {
        await using var db = Open();
        var old = Crate.Labelled("OLD-001");
        var fresh = Crate.Labelled("NEW-002");
        db.AddRange(old, fresh);
        await db.SaveChangesAsync(Ct);
        return (old.Id, fresh.Id);
    }

    private sealed class Binding(IDisposable write, IDisposable read) : IDisposable
    {
        public void Dispose()
        {
            read.Dispose();
            write.Dispose();
        }
    }
}

// Bound to the test's own flow, as the walk is, beside the suites that point the surface process-wide.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteArchiveParityTests() : ArchiveParityTests(ProviderLeg.Sqlite("archive"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerArchiveParityTests() : ArchiveParityTests(ProviderLeg.SqlServer("rask_e2e_archive"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresArchiveParityTests() : ArchiveParityTests(ProviderLeg.Postgres(ArchiveDbContext.Schema));
