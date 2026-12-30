using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     Two releases of an app on one database, the scaffolded migration of the newer applied under the older: what each adds,
///     reads and changes while both run. The rows the newer adds hold, in every column it no longer writes, a value the
///     older can read; what no value is safe in, the migration says.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class OverlapMigrationTests(ProviderLeg leg) : ParityTests<OverlapBeforeContext>(leg)
{
    [Fact]
    public async Task The_release_before_reads_every_column_it_maps_of_a_row_this_release_added()
    {
        RequireServer();
        var (expand, _) = await ScaffoldAsync();
        await OverlapSteps.ApplyAsync(Now, expand);
        await using (var now = Now())
        {
            now.Add(OverlapParcel.Labelled("by this release"));
            await now.SaveChangesAsync(Ct);
        }

        await using var old = Open();
        var read = Assert.Single(await old.Set<OverlapParcelRow>().AsNoTracking().ToListAsync(Ct));

        Assert.Equal(
            ("", "", 0, 0L, 0m, 0d, false, Guid.Empty, TimeOnly.MinValue, OverlapRoute.Sea, OverlapRoute.Sea, 5),
            (read.Label, read.Note, read.Pieces, read.Grams, read.Volume, read.Slope, read.Fragile, read.Courier, read.OpensAt, read.Route, read.Rank, read.Priority));
        Assert.Equal((0m, "", (string?)null), (read.Price.Amount, read.Price.Currency, read.Remark));
        Assert.Empty(read.Seal);
        Assert.Empty(read.Tags);
        Assert.Empty(read.Lines);
        Assert.InRange(read.ArrivedAt.Ticks - DateTime.UtcNow.Ticks, -TimeSpan.TicksPerMinute * 5, TimeSpan.TicksPerMinute * 5);
        Assert.InRange((read.SeenAt.Utc - DateTimeOffset.UtcNow).Ticks, -TimeSpan.TicksPerMinute * 5, TimeSpan.TicksPerMinute * 5);
        Assert.InRange(read.DueOn.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task Each_release_adds_and_changes_rows_the_other_reads()
    {
        RequireServer();
        var (expand, _) = await ScaffoldAsync();
        await OverlapSteps.ApplyAsync(Now, expand);
        var (ours, theirs) = (OverlapParcel.Labelled("ours"), Parcel("theirs"));
        await using (var now = Now())
        {
            now.Add(ours);
            await now.SaveChangesAsync(Ct);
        }
        await using (var old = Open())
        {
            old.Add(theirs);
            (await old.Set<OverlapParcelRow>().SingleAsync(p => p.Id == ours.Id, Ct)).Note = "noted by the release before";
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            foreach (var parcel in await now.Set<OverlapParcel>().ToListAsync(Ct))
            {
                parcel.Relabel(parcel.Label + " relabelled");
            }

            await now.SaveChangesAsync(Ct);
        }

        await using var before = Open();
        await using var after = Now();
        var kept = await before.Set<OverlapParcelRow>().AsNoTracking().ToDictionaryAsync(static p => p.Id, Ct);
        var labels = await after.Set<OverlapParcel>().AsNoTracking().ToDictionaryAsync(static p => p.Id, static p => p.Label, Ct);

        Assert.Equal(("noted by the release before", ""), (kept[ours.Id].Note, kept[ours.Id].Label));
        Assert.Equal(("theirs", "kept whole", 12.5m, "EUR"), (kept[theirs.Id].Label, kept[theirs.Id].Note, kept[theirs.Id].Price.Amount, kept[theirs.Id].Price.Currency));
        Assert.Equal(["a", "b"], kept[theirs.Id].Tags);
        Assert.Equal("one line", Assert.Single(kept[theirs.Id].Lines).What);
        Assert.Equal(("ours relabelled", " relabelled"), (labels[ours.Id], labels[theirs.Id]));
    }

    [Fact]
    public async Task Seeded_rows_keep_what_the_release_before_reads_of_them_and_gain_the_version_with_no_empty_update()
    {
        RequireServer();
        var (expand, contract) = await ScaffoldAsync();
        await OverlapSteps.ApplyAsync(Now, expand);
        await using (var old = Open())
        {
            old.Add(new OverlapKindRow { Name = "Kerosene", Hint = "red stand" });
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            now.Add(OverlapKind.Named("Lignite"));
            (await now.Set<OverlapKind>().SingleAsync(static k => k.Id == OverlapModel.Box, Ct)).Rename("Gas oil");
            await now.SaveChangesAsync(Ct);
        }

        await using var before = Open();
        await using var after = Now();
        var hints = await before.Set<OverlapKindRow>().AsNoTracking().OrderBy(static k => k.Name).Select(static k => k.Name + ": " + k.Hint).ToListAsync(Ct);
        var versions = await after.Set<OverlapKind>().AsNoTracking().OrderBy(static k => k.Name).Select(static k => k.Version).ToListAsync(Ct);

        Assert.DoesNotContain(expand.Up.Concat(expand.Down).Concat(contract.Up).Concat(contract.Down), static o => o is UpdateDataOperation { Columns.Length: 0 });
        Assert.Equal(["Gas oil: black stand", "Kerosene: red stand", "Lignite: ", "Tube: green stand"], hints);
        Assert.Equal([2, 1, 1, 1], versions.Select(static v => v.Value));
    }

    [Fact]
    public async Task A_table_this_release_does_not_have_is_whole_for_the_release_before_its_seeds_and_its_unique_index_too()
    {
        RequireServer();
        var (expand, _) = await ScaffoldAsync();
        await using (var seeding = Open())
        {
            seeding.Add(Tag("heavy", OverlapModel.Heavy));
            await seeding.SaveChangesAsync(Ct);
        }

        await OverlapSteps.ApplyAsync(Now, expand);
        await using (var old = Open())
        {
            old.Add(Tag("fragile", Guid.NewGuid()));
            (await old.Set<OverlapTagRow>().SingleAsync(static t => t.Id == OverlapModel.Heavy, Ct)).Fee.Amount = 7m;
            await old.SaveChangesAsync(Ct);
        }
        await using var twice = Open();
        twice.Add(Tag("fragile", Guid.NewGuid()));
        var refused = await Record.ExceptionAsync(() => twice.SaveChangesAsync(Ct));
        await using var before = Open();
        var badges = await before.Set<OverlapBadgeRow>().AsNoTracking().Select(static b => b.Name).ToListAsync(Ct);
        var tags = await before.Set<OverlapTagRow>().AsNoTracking().OrderBy(static t => t.Name).ToListAsync(Ct);

        Assert.NotNull(refused);
        Assert.Equal(["Heavy"], badges);
        Assert.Equal([("fragile", 3m, "EUR", "a line", true), ("heavy", 7m, "EUR", "a line", true)],
            tags.Select(static t => (t.Name, t.Fee.Amount, t.Fee.Currency, t.Lines[0].What, t.Active)));
        Assert.DoesNotContain(expand.Up, static o => o is ITableMigrationOperation { Table: "overlap_tags" or "overlap_badges" } or DropTableOperation);
    }

    [Fact]
    public async Task A_column_no_value_is_safe_in_takes_null_and_the_migration_says_the_release_before_cannot_read_it()
    {
        RequireServer();
        var (expand, _) = await ScaffoldAsync();
        var depot = new OverlapDepotRow();
        await using (var old = Open())
        {
            old.Add(depot);
            old.Add(new OverlapTicketRow { DepotId = depot.Id, Number = 7 });
            await old.SaveChangesAsync(Ct);
        }

        await OverlapSteps.ApplyAsync(Now, expand);
        await using (var both = Open())
        {
            both.Add(new OverlapTicketRow { DepotId = depot.Id, Number = 8 });
            await both.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            now.Add(OverlapTicket.Blank());
            now.Add(OverlapTicket.Blank());
            await now.SaveChangesAsync(Ct);
        }
        await using var before = Open();
        var own = await before.Set<OverlapTicketRow>().AsNoTracking().Where(t => t.DepotId == depot.Id).Select(static t => t.Number).Order().ToListAsync(Ct);

        Assert.Equal([7, 8], own);
        Assert.Contains("WARNING, no default is safe for " + Column(expand, "Depot") + ", a foreign key", expand.Said, StringComparison.Ordinal);
        Assert.Contains("WARNING, no default is safe for " + Column(expand, "Number") + ", part of a unique key", expand.Said, StringComparison.Ordinal);
        Assert.Contains("WARNING, no default is safe for grade, a column a check constraint reads", expand.Said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_next_migration_drops_every_retired_column_with_its_default_and_has_no_pending_change_before()
    {
        RequireServer();
        var (expand, contract) = await ScaffoldAsync();
        await OverlapSteps.ApplyAsync(Now, expand);
        await using (var now = Now())
        {
            now.Add(OverlapParcel.Labelled("by this release"));
            await now.SaveChangesAsync(Ct);
        }

        var pending = await OverlapSteps.IsPendingAsync(Now, contract);
        await OverlapSteps.ApplyAsync(Now, contract);
        await using (var next = Now())
        {
            next.Add(OverlapParcel.Labelled("after the drop"));
            await next.SaveChangesAsync(Ct);
        }
        await using var after = Now();
        var labels = await after.Set<OverlapParcel>().AsNoTracking().Select(static p => p.Label).Order().ToListAsync(Ct);
        await using var old = Open();
        var gone = await Record.ExceptionAsync(() => old.Set<OverlapTagRow>().ToListAsync(Ct));

        Assert.False(pending);
        Assert.Equal(["after the drop", "by this release"], labels);
        Assert.NotNull(gone);
    }

    [Fact]
    public async Task Taken_back_the_first_migration_leaves_the_release_before_its_rows_and_its_seeds()
    {
        RequireServer();
        var (expand, _) = await ScaffoldAsync();
        await using (var seeding = Open())
        {
            seeding.Add(Parcel("theirs"));
            await seeding.SaveChangesAsync(Ct);
        }

        await OverlapSteps.ApplyAsync(Now, expand);
        await OverlapSteps.TakeBackAsync(Now, expand);
        await using (var old = Open())
        {
            old.Add(Parcel("after the way back"));
            await old.SaveChangesAsync(Ct);
        }
        await using var before = Open();
        var labels = await before.Set<OverlapParcelRow>().AsNoTracking().Select(static p => p.Label).Order().ToListAsync(Ct);
        var hints = await before.Set<OverlapKindRow>().AsNoTracking().Select(static k => k.Hint).Order().ToListAsync(Ct);

        Assert.Equal(["after the way back", "theirs"], labels);
        Assert.Equal(["black stand", "green stand"], hints);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task As_scripts_run_one_deploy_after_the_other_the_two_migrations_do_the_same(bool idempotent)
    {
        RequireServer();
        SkipUnlessScripted(idempotent);
        var steps = await ScaffoldAsync();
        await OverlapScripts.ForgetAsync(Now);
        await using (var seeding = Open())
        {
            seeding.Add(Parcel("theirs"));
            await seeding.SaveChangesAsync(Ct);
        }

        var expanded = await OverlapScripts.RunAsync(Now, steps, from: null, to: OverlapScripts.Expand, idempotent);
        await using (var now = Now())
        {
            now.Add(OverlapParcel.Labelled("ours"));
            await now.SaveChangesAsync(Ct);
        }
        await using var old = Open();
        var read = await old.Set<OverlapParcelRow>().AsNoTracking().Select(static p => p.Label).Order().ToListAsync(Ct);
        // An idempotent script holds every migration, and is run again whole: the ones applied are passed over.
        var contracted = await OverlapScripts.RunAsync(Now, steps, from: idempotent ? null : OverlapScripts.Expand, to: OverlapScripts.Contract, idempotent);
        var again = idempotent ? await OverlapScripts.RunAsync(Now, steps, from: null, to: OverlapScripts.Contract, idempotent) : null;
        await using var after = Now();
        var labels = await after.Set<OverlapParcel>().AsNoTracking().Select(static p => p.Label).Order().ToListAsync(Ct);
        var gone = await Record.ExceptionAsync(() => old.Set<OverlapTagRow>().ToListAsync(Ct));

        Assert.Null(expanded);
        Assert.Equal(["", "theirs"], read);
        Assert.Null(contracted);
        Assert.Null(again);
        Assert.Equal(["ours", "theirs"], labels);
        Assert.NotNull(gone);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_script_of_both_migrations_is_refused_and_drops_nothing(bool idempotent)
    {
        RequireServer();
        SkipUnlessScripted(idempotent);
        var steps = await ScaffoldAsync();
        await OverlapScripts.ForgetAsync(Now);
        await using (var seeding = Open())
        {
            seeding.Add(Parcel("theirs"));
            await seeding.SaveChangesAsync(Ct);
        }

        var refused = await OverlapScripts.RunAsync(Now, steps, from: null, to: OverlapScripts.Contract, idempotent);
        await using var old = Open();
        var kept = Assert.Single(await old.Set<OverlapParcelRow>().AsNoTracking().ToListAsync(Ct));

        Assert.Contains("ran in this same run", Assert.IsType<DbException>(refused, exactMatch: false).Message, StringComparison.Ordinal);
        Assert.Equal(("theirs", "kept whole"), (kept.Label, kept.Note));
    }

    // SQLite has no idempotent script: EF Core writes none for it.
    private void SkipUnlessScripted(bool idempotent)
    {
        using var db = Open();
        Assert.SkipWhen(idempotent && db.Database.IsSqlite(), "EF Core writes no idempotent script for SQLite.");
    }

    private protected override OverlapBeforeContext Open() => Leg.Open<OverlapBeforeContext>(static o => new OverlapBeforeContext(o));

    private OverlapExpandContext Expanding() => Leg.Open<OverlapExpandContext>(static o => new OverlapExpandContext(o));

    private OverlapNowContext Now() => Leg.Open<OverlapNowContext>(static o => new OverlapNowContext(o));

    private Task<(OverlapStep Expand, OverlapStep Contract)> ScaffoldAsync() => OverlapSteps.ScaffoldAsync(Open, Expanding, Now);

    // A column of the tickets by the member that mapped it, whatever the naming made of it.
    private static string Column(OverlapStep expand, string member) =>
        expand.Up.OfType<AlterColumnOperation>().Single(a => a.Table == "overlap_tickets" && a.Name.StartsWith(member, StringComparison.OrdinalIgnoreCase)).Name;

    private static OverlapParcelRow Parcel(string label) => new()
    {
        Label = label,
        Note = "kept whole",
        Pieces = 3,
        SeenAt = Moment.At(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)),
        Seal = [1, 2],
        Tags = ["a", "b"],
        Price = new OverlapPrice { Amount = 12.5m, Currency = "EUR" },
        Lines = [new OverlapLine { What = "one line" }],
        Route = OverlapRoute.Road,
    };

    private static OverlapTagRow Tag(string name, Guid id) => new()
    {
        Id = id,
        Name = name,
        Fee = new OverlapPrice { Amount = 3m, Currency = "EUR" },
        Lines = [new OverlapLine { What = "a line" }],
        Active = true,
    };
}

public sealed class SqliteOverlapMigrationTests() : OverlapMigrationTests(ProviderLeg.Sqlite("overlap"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerOverlapMigrationTests() : OverlapMigrationTests(ProviderLeg.SqlServer("rask_e2e_overlap"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresOverlapMigrationTests() : OverlapMigrationTests(ProviderLeg.Postgres(OverlapModel.Schema));
