using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Testing;

#pragma warning disable RASK014 // the page below is a test's root, built with its crate's id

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

/// <summary>When a shelf was taken out of use: a moment of the app's own.</summary>
public sealed partial record ShelvedAt(DateTime Value) : Moment(Value);

/// <summary>A shelf, archived under a moment of the app's own.</summary>
public sealed class Shelf : Aggregate<Guid>
{
    private Shelf() { } // EF materialization

    public ShelvedAt? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Label { get; private set; } = "";

    public static Shelf Labelled(string label) => new() { Label = label };
}

/// <summary>A locker that keeps its <c>ArchivedAt</c> to itself: archived, and left out of a list, all the same.</summary>
public sealed class Locker : Aggregate<Guid>
{
    private Locker() { } // EF materialization

#pragma warning disable S1144 // read by nothing in the class on purpose: Rask stamps it and filters on it, the test reads the column
    private Moment? ArchivedAt { get; }
#pragma warning restore S1144

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Label { get; private set; } = "";

    public static Locker Labelled(string label) => new() { Label = label };
}

/// <summary>A cabinet that keeps an <c>ArchivedAt</c> of the app's own moment to itself: mapped by its name, as its instant.</summary>
public sealed class Cabinet : Aggregate<Guid>
{
    private Cabinet() { } // EF materialization

#pragma warning disable S1144 // read by nothing in the class on purpose: Rask stamps it and filters on it, the test reads the column
    private ShelvedAt? ArchivedAt { get; }
#pragma warning restore S1144

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Label { get; private set; } = "";

    public static Cabinet Labelled(string label) => new() { Label = label };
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
        ValueObjectColumn.Map(modelBuilder.Entity<Shelf>().Property(s => s.ArchivedAt), (ShelvedAt v) => v.Utc.UtcDateTime);
        modelBuilder.Entity<Locker>();
        ValueObjectColumn.Map(modelBuilder.Entity<Cabinet>().Property<ShelvedAt?>("ArchivedAt"), (ShelvedAt v) => v.Utc.UtcDateTime);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>One crate as a list reads it, in use or archived, and a button that archives or restores it as a row's menu does.</summary>
public sealed partial class ArchivedCratesPage(Guid id, bool archived) : Component
{
    private Query<List<CrateRead>> Crates => Query(() => Crate.Where(c => c.Id == id).Archived(archived));

    protected override Component? Render() =>
        Markup.Div[(Crates.Data ?? []).Select(row => Markup.Div.Key(row.Id)[
            Markup.P[row.Label],
            Markup.Button.OnClick(() => Press(row))["Press"]
        ])];

    private static Task Press(IArchivableRow row) => row.IsArchived ? row.Restore() : row.Archive();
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
    public async Task A_row_changed_since_the_page_read_it_is_told_once_and_the_second_press_archives_it_and_then_restores_it()
    {
        RequireServer();
        var (old, _) = await SeedAsync();
        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());
        using var toasts = Toast.Fake();

        var list = Rendered.Render(new ArchivedCratesPage(old, archived: false));
        await list.Settled();
        await Crate.Relabel(old, "OLD-002", Ct);
        await list.Click("Press");
        var toldOnce = (toasts.Shown(ShownWrites.Message).Count, await IsArchivedAsync(old));
        await list.Settled();
        await list.Click("Press");
        var archived = await IsArchivedAsync(old);

        var archive = Rendered.Render(new ArchivedCratesPage(old, archived: true));
        await archive.Settled();
        await Crate.Restore(old, Ct);
        await Crate.Relabel(old, "OLD-003", Ct);
        await Crate.Archive(old, Ct);
        await archive.Click("Press");
        var toldTwice = (toasts.Shown(ShownWrites.Message).Count, await IsArchivedAsync(old));
        await archive.Settled();
        await archive.Click("Press");

        Assert.Equal((1, false), toldOnce);
        Assert.True(archived);
        Assert.Equal((2, true), toldTwice);
        Assert.False(await IsArchivedAsync(old));
    }

    private async Task<bool> IsArchivedAsync(Guid crate)
    {
        await using var db = Open();
        return (await db.Set<Crate>().AsNoTracking().SingleAsync(c => c.Id == crate, Ct)).ArchivedAt is not null;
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

    [Fact]
    public async Task A_private_ArchivedAt_of_the_app_s_own_moment_archives_and_leaves_the_row_out_of_the_list()
    {
        RequireServer();
        Guid cabinet;
        await using (var db = Open())
        {
            var old = Cabinet.Labelled("C-OLD");
            db.AddRange(old, Cabinet.Labelled("C-NEW"));
            await db.SaveChangesAsync(Ct);
            cabinet = old.Id;
        }

        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());
        await Cabinet.Archive(cabinet, new RowVersion(1), Ct);

        Assert.Equal(["C-NEW"], await Cabinet.Select(c => c.Label));
        Assert.Equal(["C-OLD"], await Cabinet.Where(c => c.Label != "").Archived(true).Select(c => c.Label));
        await using var read = Open();
        Assert.IsType<ShelvedAt>(await read.Set<Cabinet>().Where(c => c.Id == cabinet).Select(c => EF.Property<ShelvedAt?>(c, "ArchivedAt")).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_moment_of_the_app_s_own_and_a_private_ArchivedAt_archive_and_leave_the_row_out_of_the_list_alike()
    {
        RequireServer();
        Guid shelf;
        Guid locker;
        await using (var db = Open())
        {
            var oldShelf = Shelf.Labelled("S-OLD");
            var oldLocker = Locker.Labelled("L-OLD");
            db.AddRange(oldShelf, Shelf.Labelled("S-NEW"), oldLocker, Locker.Labelled("L-NEW"));
            await db.SaveChangesAsync(Ct);
            (shelf, locker) = (oldShelf.Id, oldLocker.Id);
        }

        using var bound = Bind();
        using var admin = Current.UsePrincipal(Administrator());
        await Shelf.Archive(shelf, new RowVersion(1), Ct);
        await Locker.Archive(locker, new RowVersion(1), Ct);

        Assert.Equal(["S-NEW"], await Shelf.Select(s => s.Label));
        Assert.Equal(["S-OLD"], await Shelf.Where(s => s.Label != "").Archived(true).Select(s => s.Label));
        Assert.Equal(["L-NEW"], await Locker.Select(l => l.Label));
        Assert.Equal(["L-OLD"], await Locker.Where(l => l.Label != "").Archived(true).Select(l => l.Label));
        await using var read = Open();
        Assert.IsType<ShelvedAt>((await read.Set<Shelf>().AsNoTracking().SingleAsync(s => s.Id == shelf, Ct)).ArchivedAt);
        Assert.NotNull(await read.Set<Locker>().Where(l => l.Id == locker).Select(l => EF.Property<Moment?>(l, "ArchivedAt")).SingleAsync(Ct));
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
