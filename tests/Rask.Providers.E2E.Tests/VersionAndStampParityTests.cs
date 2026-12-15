using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A crate: no marker interface, and still a <c>Version</c> (every aggregate has one) and the two stamps it declares,
///     get-only — Rask writes them through their backing fields.
/// </summary>
public sealed class StampedCrate : Aggregate<int>
{
    private StampedCrate() { } // EF materialization

    public Moment CreatedAt { get; }

    public Moment UpdatedAt { get; }

    public string Label { get; private set; } = "";

    public int From { get; private set; }

    public int To { get; private set; }

    public static StampedCrate Labelled(string label) => new() { Label = label };

    public void Relabel(string label) => Label = label;

    // Two numbers: the checked entry takes three, the unchecked one two, and neither is read as the other.
    public void Move(int from, int to) => (From, To) = (from, to);
}

/// <summary>A crate that keeps its stamps to itself: protected and private, stamped all the same.</summary>
public class HiddenStampCrate : Aggregate<int>
{
    protected HiddenStampCrate() { } // EF materialization

    protected Moment CreatedAt { get; }

#pragma warning disable S1144 // read by nothing in the class on purpose: Rask stamps it, the test reads the column
    private Moment UpdatedAt { get; }
#pragma warning restore S1144

    public string Label { get; private set; } = "";

    public static HiddenStampCrate Labelled(string label) => new() { Label = label };

    public void Relabel(string label) => Label = label;
}

public sealed class StampedCrateDbContext(DbContextOptions<StampedCrateDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_version_stamps";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<StampedCrate>();
        modelBuilder.Entity<HiddenStampCrate>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The <c>Version</c> every aggregate has and the stamps a class declares, on every provider: a save from a stale copy
///     refused, an entry's version checked when given and not when left out, and the stamps written on create and on a save
///     that changes something — and left alone by one that changes nothing.
/// </summary>
public abstract class VersionAndStampParityTests(ProviderLeg leg) : ParityTests<StampedCrateDbContext>(leg)
{
    private protected override StampedCrateDbContext Open() => Leg.Open<StampedCrateDbContext>(o => new StampedCrateDbContext(o));

    [Fact]
    public async Task An_aggregate_that_says_nothing_has_a_version_token_and_a_new_row_starts_at_1()
    {
        RequireServer();

        var crate = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            return made;
        });

        await using var db = Open();
        Assert.True(db.Model.FindEntityType(typeof(StampedCrate))!.FindProperty(Columns.Version)!.IsConcurrencyToken);
        Assert.Equal(new RowVersion(1), await db.Set<StampedCrate>().Where(c => c.Id == crate.Id).Select(c => c.Version).SingleAsync(Ct));
    }

    [Fact]
    public async Task The_RowVersion_is_an_int_column_and_round_trips_as_the_version_it_was_saved_at()
    {
        RequireServer();

        var (made, read) = await OnTheSurface(async () =>
        {
            var crate = StampedCrate.Labelled("A");
            await crate.Save(cancellationToken: Ct);
            await StampedCrate.Relabel(crate.Id, "B", Ct);
            return (crate.Id, await StampedCrate.Find(crate.Id, Ct));
        });

        await using var db = Open();
        var version = db.Model.FindEntityType(typeof(StampedCrate))!.FindProperty(Columns.Version)!;
        Assert.Equal((typeof(RowVersion), typeof(int)), (version.ClrType, version.GetTypeMapping().Converter?.ProviderClrType));
        Assert.Contains("int", version.GetColumnType(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new RowVersion(2), read.Version);
        Assert.Equal(1, await db.Set<StampedCrate>().CountAsync(c => c.Id == made && c.Version == new RowVersion(2), Ct));
    }

    [Fact]
    public async Task A_save_from_a_stale_copy_is_refused_and_the_newer_save_stays()
    {
        RequireServer();

        var refused = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            var first = await StampedCrate.Find(made.Id, Ct);
            var second = await StampedCrate.Find(made.Id, Ct);
            first.Relabel("B");
            await first.Save(cancellationToken: Ct);
            second.Relabel("C");
            return await Assert.ThrowsAsync<Stale>(() => second.Save(cancellationToken: Ct));
        });

        await using var db = Open();
        Assert.NotNull(refused);
        var stored = await db.Set<StampedCrate>().AsNoTracking().SingleAsync(Ct);
        Assert.Equal(("B", 2), (stored.Label, stored.Version.Value));
    }

    [Fact]
    public async Task An_entry_given_a_stale_version_is_refused_and_one_given_none_saves()
    {
        RequireServer();

        var (refused, label) = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            await StampedCrate.Relabel(made.Id, new RowVersion(1), "B", Ct);
            var stale = await Assert.ThrowsAsync<Stale>(() => StampedCrate.Relabel(made.Id, new RowVersion(1), "C", Ct));
            await StampedCrate.Relabel(made.Id, "D", Ct);
            return (stale, (await StampedCrate.Find(made.Id, Ct)).Label);
        });

        await using var db = Open();
        Assert.NotNull(refused);
        Assert.Equal("D", label);
        Assert.Equal(new RowVersion(3), await db.Set<StampedCrate>().Select(c => c.Version).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_two_number_entry_reads_one_way_in_each_shape()
    {
        RequireServer();

        var (unchecked_, checked_) = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            await StampedCrate.Move(made.Id, 3, 4, Ct);
            var first = await StampedCrate.Find(made.Id, Ct);
            await StampedCrate.Move(made.Id, first.Version, 5, 6, Ct);
            var second = await StampedCrate.Find(made.Id, Ct);
            return ((first.From, first.To), (second.From, second.To));
        });

        Assert.Equal((3, 4), unchecked_);
        Assert.Equal((5, 6), checked_);
    }

    [Fact]
    public async Task The_stamps_are_written_on_create_and_on_a_change_and_left_alone_by_a_save_of_nothing()
    {
        RequireServer();
        var start = DateTimeOffset.UtcNow.AddMinutes(-5);

        var (created, unchanged, changed) = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            var fresh = await StampedCrate.Find(made.Id, Ct);
            await fresh.Save(cancellationToken: Ct);
            var untouched = await StampedCrate.Find(made.Id, Ct);
            untouched.Relabel("B");
            await untouched.Save(cancellationToken: Ct);
            var after = await StampedCrate.Find(made.Id, Ct);
            return (fresh, untouched, after);
        });

        Assert.InRange(created.CreatedAt.Utc, start, DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal(created.CreatedAt, created.UpdatedAt);
        Assert.Equal(created.CreatedAt.Utc.UtcTicks, unchanged.CreatedAt.Utc.UtcTicks);
        Assert.Equal(created.UpdatedAt.Utc.UtcTicks, unchanged.UpdatedAt.Utc.UtcTicks);
        Assert.Equal(1, unchanged.Version.Value);
        Assert.Equal(created.CreatedAt, changed.CreatedAt);
        Assert.True(changed.UpdatedAt.Utc >= created.UpdatedAt.Utc);
        Assert.Equal(2, changed.Version.Value);
    }

    // TEMPORARY diagnosis (domain-model car): what a save of nothing marks modified.
    [Fact]
    public async Task Diagnose_a_save_of_nothing()
    {
        RequireServer();

        var report = await OnTheSurface(async () =>
        {
            var made = StampedCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            var fresh = await StampedCrate.Find(made.Id, Ct);
            await using var db = Db.CreateContext();
            var remembered = AggregateSave.ReadOf(fresh) is null ? "nothing remembered" : "remembered";
            var seen = new System.Text.StringBuilder();
            db.ChangeTracker.StateChanged += (_, e) => seen.Append(e.OldState).Append(" -> ").Append(e.NewState).Append(" | ")
                .Append(string.Join("; ", e.Entry.Properties.Where(static p => p.IsModified)
                    .Select(static p => $"{p.Metadata.Name}: {p.OriginalValue} -> {p.CurrentValue}")))
                .Append(" | ").AppendLine(Environment.StackTrace);
            await AggregateSave.StageAsync(db, fresh, Ct);
            await StaleWrite.SaveAsync(db, Ct);
            return remembered + " | " + seen;
        });

        Assert.Fail(report);
    }

    [Fact]
    public async Task A_protected_and_a_private_stamp_are_written_all_the_same()
    {
        RequireServer();
        var start = DateTimeOffset.UtcNow.AddMinutes(-5);

        var id = await OnTheSurface(async () =>
        {
            var made = HiddenStampCrate.Labelled("A");
            await made.Save(cancellationToken: Ct);
            await HiddenStampCrate.Relabel(made.Id, "B", Ct);
            return made.Id;
        });

        await using var db = Open();
        var stamps = await db.Set<HiddenStampCrate>().Where(c => c.Id == id)
            .Select(c => new { Created = EF.Property<Moment>(c, Columns.CreatedAt), Updated = EF.Property<Moment>(c, Columns.UpdatedAt) })
            .SingleAsync(Ct);
        Assert.InRange(stamps.Created.Utc, start, DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.True(stamps.Updated.Utc >= stamps.Created.Utc);
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteVersionAndStampParityTests() : VersionAndStampParityTests(ProviderLeg.Sqlite("version-stamps"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerVersionAndStampParityTests() : VersionAndStampParityTests(ProviderLeg.SqlServer("rask_e2e_version_stamps"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresVersionAndStampParityTests() : VersionAndStampParityTests(ProviderLeg.Postgres(StampedCrateDbContext.Schema));
