using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.QueryHeavy.Archiving;

/// <summary>
/// An archivable aggregate is archived and restored through its generated entries, by whom its Update admits — an
/// administrator alone on a shared one and on the tenant. Archived, it is offered by no picker and listed by no query but
/// the archived filter, every write to it is refused but its restore, and what points at it still names it. A child is
/// archived by its parent, through its own opener, and is as read-only as its archived parent. An archived tenant refuses every write of its own; restored, it is as it was.
/// </summary>
public sealed class ArchivingTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose()
    {
        CurrentRows.Reset();
        _sqlite.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_dispatcher_archives_a_freighter_and_restores_it_as_they_update_it()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        await Freighter.Archive(freighter, new RowVersion(1), Token);
        var archived = (await Freighter.Find(freighter, Token))!.ArchivedAt is not null;
        await Freighter.Restore(freighter, new RowVersion(2), Token);

        Assert.True(archived);
        Assert.False((await Freighter.Find(freighter, Token))!.ArchivedAt is not null);
    }

    [Fact]
    public async Task Many_freighters_are_archived_and_restored_in_one_write_or_none()
    {
        await using var database = await StartAsync();
        var (acme, first) = await FreighterAsync("ABC-123");
        var second = await FreighterAsync(acme, "XYZ-999");

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        await Freighter.Archive(second, new RowVersion(1), Token);
        var refused = await Assert.ThrowsAsync<RowsRefused<Guid>>(() => Freighter.Archive([first, second], Token));
        var listed = await Freighter.Select(f => f.Plate);
        await Freighter.Archive([first], Token);
        var archived = await Freighter.Count(Token);
        await Freighter.Restore([first, second], Token);

        Assert.IsType<Archived>(Assert.Single(refused.Rows).Refusal);
        Assert.Equal((second, 1), (refused.Rows[0].Row, refused.Rows[0].Index));
        Assert.Equal(["ABC-123"], listed);
        Assert.Equal((0, 2), (archived, await Freighter.Count(Token)));
    }

    [Fact]
    public async Task Archiving_asks_the_aggregates_Update_rule_on_a_tenants_own_and_an_administrators_on_a_shared_one()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        var grade = PackageGrade.Named("Box");
        await grade.Save(cancellationToken: Token);

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Driver"));
        var lorryRefused = await Assert.ThrowsAnyAsync<Forbidden>(() => Freighter.Archive(freighter, new RowVersion(1), Token));
        var gradeRefused = await Assert.ThrowsAnyAsync<Forbidden>(() => PackageGrade.Archive(grade.Id, new RowVersion(1), Token));
        var haulierRefused = await Assert.ThrowsAnyAsync<Forbidden>(() => Fleet.Archive(acme, new RowVersion(1), Token));

        Assert.NotNull(lorryRefused);
        Assert.NotNull(gradeRefused);
        Assert.NotNull(haulierRefused);
        Assert.False((await Freighter.Find(freighter, Token))!.ArchivedAt is not null);
    }

    [Fact]
    public async Task A_rows_menu_offers_the_archive_to_exactly_whom_the_rule_admits()
    {
        await using var database = await StartAsync();
        var (acme, _) = await FreighterAsync("ABC-123");

        using var tenant = TenantInFlight.Use(acme);
        var row = (IArchivableRow)(await Freighter.Where(l => l.Plate == "ABC-123")).Single();

        bool dispatcher, driver;
        using (Current.UsePrincipal(Signed("Dispatcher")))
        {
            dispatcher = row.MayArchive;
        }
        using (Current.UsePrincipal(Signed("Driver")))
        {
            driver = row.MayArchive;
        }

        Assert.True(dispatcher);
        Assert.False(driver);
        Assert.False(row.IsArchived);
    }

    // A row's menu archives and restores as it deletes: by what its reader has before them, not by the version it was read at.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rows_menu_over_a_freighter_changed_since_tells_the_reader_once_and_the_next_press_goes_through(bool restore)
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var (row, shownAt) = await RowSavedSinceAsync(freighter, restore);
        var page = Tests.ShownWritesTests.ShownPage.Showing(freighter, shownAt);

        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Pressed(row, restore)));
        var afterTheFirst = (await Freighter.Find(freighter, Token))!.ArchivedAt is not null;
        await OnPage(page, () => Pressed(row, restore));

        Assert.Equal((true, ShownWrites.Message, 1), (refused.Reread, refused.Sentence, page.Tellings));
        Assert.Equal(restore, afterTheFirst);
        Assert.Equal(!restore, (await Freighter.Find(freighter, Token))!.ArchivedAt is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rows_menu_goes_through_at_once_when_nothing_its_reader_sees_changed_though_the_version_moved(bool restore)
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var (row, shownAt) = await RowSavedSinceAsync(freighter, restore);
        var page = Tests.ShownWritesTests.ShownPage.Showing(freighter, shownAt, stillShows: static _ => true);

        await OnPage(page, () => Pressed(row, restore));

        Assert.Equal(0, page.Tellings);
        Assert.Equal(!restore, (await Freighter.Find(freighter, Token))!.ArchivedAt is not null);
        var now = ((IStoredAggregate)(await Freighter.Find(freighter, Token))!).Version;
        Assert.Equal([(freighter, now)], page.Saves);
    }

    [Fact]
    public async Task A_rows_menu_over_a_freighter_deleted_meanwhile_says_so_and_the_page_reads_it_again()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var row = (await Freighter.Where(l => l.Id == freighter)).Single();
        var page = Tests.ShownWritesTests.ShownPage.Showing(freighter, row.Version);
        // Freighter opens no Delete: the row goes as another program would take it.
        await database.Context.Set<Freighter>().Where(l => l.Id == freighter).ExecuteDeleteAsync(Token);

        var refused = await Assert.ThrowsAsync<RowMissing>(() => OnPage(page, () => Pressed(row, restore: false)));

        Assert.Equal((true, ShownWrites.DeletedMeanwhileMessage), (refused.Reread, refused.Sentence));
        Assert.Equal([(freighter, (RowVersion?)null)], page.Refusals);
    }

    [Fact]
    public async Task An_archive_at_a_version_the_call_gives_is_strict_on_a_page_too()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var (row, shownAt) = await RowSavedSinceAsync(freighter, archived: false);
        var page = Tests.ShownWritesTests.ShownPage.Showing(freighter, shownAt, stillShows: static _ => true);

        var first = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Freighter.Archive(row.Id, row.Version, Token)));
        var second = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Freighter.Archive(row.Id, row.Version, Token)));

        Assert.Equal((false, false, 0), (first.Reread, second.Reread, page.Tellings));
        Assert.Null((await Freighter.Find(freighter, Token))!.ArchivedAt);
    }

    // The row as a list read it, in use or archived, and a save of somebody else's since.
    private static async Task<(FreighterRead Row, RowVersion ShownAt)> RowSavedSinceAsync(Guid freighter, bool archived)
    {
        if (archived)
        {
            await Freighter.Archive(freighter, new RowVersion(1), Token);
        }

        var row = (await Freighter.Where(l => l.Id == freighter).Archived(archived)).Single();
        if (archived)
        {
            // Restored and archived again by somebody else: an archived row takes no other write.
            await Freighter.Restore(freighter, row.Version, Token);
            await Freighter.Archive(freighter, Token);
        }
        else
        {
            await Freighter.Repaint(freighter, row.Version, "XYZ-999", Token);
        }

        return (row, row.Version);
    }

    private static Task Pressed(IArchivableRow row, bool restore) => restore ? row.Restore() : row.Archive();

    private static async Task OnPage(Tests.ShownWritesTests.ShownPage page, Func<Task> press)
    {
        using (Tests.ShownWritesTests.ShownPage.Use(page))
        {
            await press();
        }
    }

    [Fact]
    public async Task An_archived_freighter_is_listed_only_by_the_archived_filter_and_offered_by_no_picker_but_named_where_held()
    {
        await using var database = await StartAsync();
        var (acme, gone) = await FreighterAsync("OLD-001");
        await FreighterAsync(acme, "NEW-002");
        await ArchiveAsync(acme, gone);

        using var tenant = TenantInFlight.Use(acme);
        var listed = await Freighter.Select(l => l.Plate);
        var archived = await Freighter.Where(l => l.Plate != "").Archived(true).Select(l => l.Plate);
        var page = await Freighter.ChoicePage(l => l.Plate, "", 0, 10, picked: [gone], cancellationToken: Token);
        var held = await Freighter.Choice(gone, l => l.Plate, cancellationToken: Token);

        Assert.Equal(["NEW-002"], listed);
        Assert.Equal(["OLD-001"], archived);
        Assert.Equal(["NEW-002"], page.Rows.Select(r => r.Text));
        Assert.Equal(["OLD-001"], page.Picked.Select(r => r.Text));
        Assert.Equal("OLD-001", held?.Text);
    }

    [Fact]
    public async Task Every_write_to_an_archived_freighter_is_refused_but_its_restore()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        await ArchiveAsync(acme, freighter);

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var repaint = await Assert.ThrowsAsync<Archived>(() => Freighter.Repaint(freighter, new RowVersion(2), "XYZ-999", Token));
        var again = await Assert.ThrowsAsync<Archived>(() => Freighter.Archive(freighter, new RowVersion(2), Token));
        var found = (await Freighter.Find(freighter, Token))!;
        found.Repaint("XYZ-999");
        var save = await Assert.ThrowsAsync<Archived>(() => found.Save(cancellationToken: Token));

        Assert.NotNull(repaint);
        Assert.NotNull(again);
        Assert.NotNull(save);
        Assert.Equal("ABC-123", (await Freighter.Find(freighter, Token))!.Plate);
    }

    [Fact]
    public async Task A_walk_of_many_freighters_passes_the_archived_one_by_and_one_of_the_archived_alone_is_refused()
    {
        await using var database = await StartAsync();
        var (acme, gone) = await FreighterAsync("OLD-001");
        await FreighterAsync(acme, "NEW-002");
        await ArchiveAsync(acme, gone);

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        await Freighter.Where(l => l.Plate != "").ForEach(f => f.Repaint(f.Plate + "!"));
        var refused = await Assert.ThrowsAsync<Archived>(() => Freighter.Where(l => l.Plate != "").Archived(true).ForEach(f => f.Repaint("XYZ-999")));

        Assert.NotNull(refused);
        Assert.Equal(["NEW-002!"], await Freighter.Select(l => l.Plate));
        Assert.Equal(["OLD-001"], await Freighter.Where(l => l.Plate != "").Archived(true).Select(l => l.Plate));
    }

    [Fact]
    public async Task An_archived_freighters_dollies_are_as_read_only_as_it_is_until_its_restore_and_then_change_again()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123", "T-1", "T-2");
        await ArchiveAsync(acme, freighter);

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var refused = await Assert.ThrowsAsync<Archived>(() => Freighter.Retire(freighter, new RowVersion(2), "T-1", Token));
        var unchanged = (await Freighter.Find(freighter, Token))!.Dollies.Where(d => d.ArchivedAt is null).Count();
        await Freighter.Restore(freighter, new RowVersion(2), Token);
        await Freighter.Retire(freighter, new RowVersion(3), "T-1", Token);

        Assert.NotNull(refused);
        Assert.Equal(2, unchanged);
        Assert.Equal(["T-2"], (await Freighter.Find(freighter, Token))!.Dollies.Where(d => d.ArchivedAt is null).Select(d => d.Label));
    }

    [Fact]
    public async Task An_old_errand_still_names_its_archived_freighter()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        using (TenantInFlight.Use(acme))
        {
            await Errand.By(freighter, "Győr–Wien").Save(cancellationToken: Token);
        }
        await ArchiveAsync(acme, freighter);

        using var tenant = TenantInFlight.Use(acme);
        var errands = await Errand.Select(t => t.Route + ": " + t.Freighter.Plate);

        Assert.Equal(["Győr–Wien: ABC-123"], errands);
    }

    [Fact]
    public async Task A_freighter_archives_its_dolly_which_no_picker_offers_but_the_one_holding_it_names_and_restores_it()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123", "T-1", "T-2");

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        await Freighter.Retire(freighter, new RowVersion(1), "T-1", Token);
        var retired = (await Freighter.Find(freighter, Token))!;
        var held = retired.Dollies.Single(t => t.Label == "T-1").Id;
        var page = await Dolly.ChoicePage(t => t.Label, "", 0, 10, picked: [held], cancellationToken: Token);
        var listed = await Dolly.Select(t => t.Label);
        await Freighter.Recall(freighter, new RowVersion(2), "T-1", Token);

        Assert.Equal(["T-2"], retired.Dollies.Where(d => d.ArchivedAt is null).Select(t => t.Label));
        Assert.Equal(["T-1"], retired.Dollies.Where(d => d.ArchivedAt is not null).Select(t => t.Label));
        Assert.Equal(["T-2"], page.Rows.Select(r => r.Text));
        Assert.Equal(["T-1"], page.Picked.Select(r => r.Text));
        Assert.Equal(["T-2"], listed);
        Assert.Equal(2, (await Freighter.Find(freighter, Token))!.Dollies.Where(d => d.ArchivedAt is null).Count());
    }

    [Fact]
    public async Task An_archived_fleet_refuses_every_write_of_its_own_by_entry_or_by_save_and_restored_takes_them_again()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123");
        var grade = PackageGrade.Named("Box");
        await grade.Save(cancellationToken: Token);
        await AsAdministratorAsync(() => Fleet.Archive(acme, new RowVersion(1), Token));

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var entry = await Assert.ThrowsAsync<Archived>(() => Freighter.Repaint(freighter, new RowVersion(1), "XYZ-999", Token));
        // A job's or an outbox handler's write: a save under the tenant its row restored.
        var save = await Assert.ThrowsAsync<Archived>(() => Errand.By(freighter, "Győr–Wien").Save(cancellationToken: Token));
        var read = await Freighter.Select(l => l.Plate);
        await PackageGrade.Rename(grade.Id, new RowVersion(1), "Tube", Token);
        await AsAdministratorAsync(() => Fleet.Restore(acme, new RowVersion(2), Token));
        await Freighter.Repaint(freighter, new RowVersion(1), "XYZ-999", Token);

        Assert.NotNull(entry);
        Assert.NotNull(save);
        Assert.Equal(["ABC-123"], read);
        Assert.Equal("XYZ-999", (await Freighter.Find(freighter, Token))!.Plate);
        Assert.False(CurrentRows.TenantArchived(acme));
    }

    [Fact]
    public async Task Whether_a_tenant_is_archived_is_read_off_its_row()
    {
        await using var database = await StartAsync();
        var (acme, _) = await FreighterAsync("ABC-123");
        var (globex, _) = await FreighterAsync("GLX-001");

        await AsAdministratorAsync(() => Fleet.Archive(acme, new RowVersion(1), Token));

        Assert.True(await CurrentRows.TenantArchivedAsync(acme, Token));
        Assert.False(await CurrentRows.TenantArchivedAsync(globex, Token));
    }

    [Fact]
    public async Task A_freighter_archives_its_dolly_through_the_dollys_own_opener_and_the_save_writes_the_stamp()
    {
        await using var database = await StartAsync();
        var (acme, freighter) = await FreighterAsync("ABC-123", "T-1");

        using var tenant = TenantInFlight.Use(acme);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var found = (await Freighter.Find(freighter, Token))!;
        found.Retire("T-1");
        found.Retire("T-1");
        await found.Save(cancellationToken: Token);

        Assert.NotNull((await Freighter.Find(freighter, Token))!.Dollies.Single().ArchivedAt);
    }

    [Fact]
    public async Task An_aggregate_archived_in_code_is_stamped_and_archiving_it_again_is_refused()
    {
        await using var database = await StartAsync();
        var grade = PackageGrade.Named("Box");

        grade.Archive();
        var stamped = grade.ArchivedAt;
        var again = Assert.Throws<Archived>(grade.Archive);
        grade.Restore();

        Assert.NotNull(stamped);
        Assert.NotNull(again);
        Assert.Null(grade.ArchivedAt);
    }

    [Fact]
    public async Task A_type_without_an_ArchivedAt_cannot_be_archived_even_when_it_opens_Archive()
    {
        await using var database = await StartAsync();
        var wharf = Wharf.At("North");

        var refused = Assert.Throws<InvalidOperationException>(wharf.Archive);

        Assert.Contains("ArchivedAt", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_private_ArchivedAt_still_hides_the_archived_row_and_refuses_its_writes()
    {
        await using var database = await StartAsync();
        var old = Carton.Labelled("OLD");
        await old.Save(cancellationToken: Token);
        await Carton.Labelled("NEW").Save(cancellationToken: Token);

        await AsAdministratorAsync(() => Carton.Archive(old.Id, new RowVersion(1), Token));
        var listed = await Carton.Select(p => p.Label);
        var archived = await Carton.Where(p => p.Label != "").Archived(true).Select(p => p.Label);
        var refused = await Assert.ThrowsAsync<Archived>(() => AsAdministratorAsync(() => Carton.Relabel(old.Id, new RowVersion(2), "XYZ", Token)));

        Assert.Equal(["NEW"], listed);
        Assert.Equal(["OLD"], archived);
        Assert.NotNull(refused);
    }

    [Fact]
    public async Task A_tenant_that_opens_no_Archive_is_archived_by_its_own_ArchivedAt_and_refuses_every_write_in_it()
    {
        await using var database = await StartAsync(seaports: true);
        var (closed, open) = (Seaport.Named("Rotterdam"), Seaport.Named("Hamburg"));
        await closed.Save(cancellationToken: Token);
        await open.Save(cancellationToken: Token);

        await AsAdministratorAsync(() => Seaport.Close(closed.Id, new RowVersion(1), Token));
        Archived refused;
        using (TenantInFlight.Use(closed.Id))
        {
            refused = await Assert.ThrowsAsync<Archived>(() => Pontoon.Labelled("B-1").Save(cancellationToken: Token));
        }

        using (TenantInFlight.Use(open.Id))
        {
            await Pontoon.Labelled("B-1").Save(cancellationToken: Token);
        }

        Assert.NotNull(refused);
        Assert.True(CurrentRows.TenantArchived(closed.Id));
        Assert.True(await CurrentRows.TenantArchivedAsync(closed.Id, Token));
        Assert.False(await CurrentRows.TenantArchivedAsync(open.Id, Token));
    }

    [Fact]
    public async Task A_tenant_that_opens_no_Archive_gets_no_run_once_its_ArchivedAt_is_set()
    {
        await using var database = await StartAsync(seaports: true);
        var (closed, open) = (Seaport.Named("Rotterdam"), Seaport.Named("Hamburg"));
        await closed.Save(cancellationToken: Token);
        await open.Save(cancellationToken: Token);

        await AsAdministratorAsync(() => Seaport.Close(closed.Id, new RowVersion(1), Token));

        Assert.Equal([open.Id], await CurrentRows.TenantKeys(Token));
    }

    private static async Task<(Guid Fleet, Guid Freighter)> FreighterAsync(string plate, params string[] dollies)
    {
        var fleet = Fleet.Named(plate[..3]);
        await fleet.Save(cancellationToken: Token);
        return (fleet.Id, await FreighterAsync(fleet.Id, plate, dollies));
    }

    private static async Task<Guid> FreighterAsync(Guid fleet, string plate, params string[] dollies)
    {
        using var tenant = TenantInFlight.Use(fleet);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        var freighter = Freighter.Plated(plate, dollies);
        await freighter.Save(cancellationToken: Token);
        return freighter.Id;
    }

    private static async Task ArchiveAsync(Guid fleet, Guid freighter)
    {
        using var tenant = TenantInFlight.Use(fleet);
        using var signedIn = Current.UsePrincipal(Signed("Dispatcher"));
        await Freighter.Archive(freighter, new RowVersion(1), Token);
    }

    private static async Task AsAdministratorAsync(Func<Task> write)
    {
        using var signedIn = Current.UsePrincipal(Signed(Role.Admin.Name));
        await write();
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartAsync(bool seaports = false)
    {
        CurrentRows.Use(seaports
            ? (CurrentRow)new CurrentRow<SeaportRead, Guid>(CurrentRowKind.Tenant, typeof(Seaport), static key => row => row.Id == key, static row => row.Id)
            : new CurrentRow<FleetRead, Guid>(CurrentRowKind.Tenant, typeof(Fleet), static key => row => row.Id == key, static row => row.Id));
        return TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
    }
}
