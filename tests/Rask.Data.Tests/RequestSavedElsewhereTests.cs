using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Messaging;
using Rask.Wire;

namespace Rask.Data.Tests;

using ShownPage = ShownWritesTests.ShownPage;

/// <summary>
///     An entry called with a request that was read off the store (<c>Galleon.UpdateRequest.Of(id)</c>) while somebody else
///     saved the aggregate: saved when nothing the request holds changed, refused when something did — once for a page, whose
///     reader is told and saves with the next press. A request nobody read and a version the caller gives are checked as the
///     version says.
/// </summary>
public sealed class RequestSavedElsewhereTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_the_request_never_held_saved_meanwhile_is_kept_and_the_request_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Arm(id, 9, Token);

        request.Name = "Ranger";
        await Galleon.Update(id, request, Token);

        var stored = (await database.Load<Galleon>(id, Token))!;
        Assert.Equal(("Ranger", 9, new RowVersion(3)), (stored.Name, stored.Guns, stored.Version));
    }

    [Fact]
    public async Task On_no_page_nobody_is_told_so_a_name_saved_meanwhile_is_refused_every_time()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Update(id, "Theirs", Token);

        request.Name = "Mine";
        var first = await Assert.ThrowsAsync<Stale>(() => Galleon.Update(id, request, Token));
        await Assert.ThrowsAsync<Stale>(() => Galleon.Update(id, request, Token));

        Assert.Equal((false, StaleWrite.Message), (first.Reread, first.Sentence));
        Assert.Equal("Theirs", (await database.Load<Galleon>(id, Token))!.Name);
    }

    [Fact]
    public async Task On_a_page_a_name_saved_meanwhile_is_refused_once_and_the_page_reads_it_again_then_the_next_press_saves()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var page = ShownPage.Showing();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Update(id, "Theirs", Token);

        request.Name = "Mine";
        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, request, Token)));
        var kept = (await database.Load<Galleon>(id, Token))!.Name;
        await OnPage(page, () => Galleon.Update(id, request, Token));

        Assert.Equal((true, ShownWrites.Message), (refused.Reread, refused.Sentence));
        Assert.Equal([(id, (RowVersion?)new RowVersion(2))], page.Refusals);
        Assert.Equal([(id, new RowVersion(3))], page.Saves);
        Assert.Equal(("Theirs", "Mine"), (kept, (await database.Load<Galleon>(id, Token))!.Name));
    }

    [Fact]
    public async Task A_copy_made_by_hand_and_a_version_the_caller_gives_are_held_to_that_version_even_when_nothing_differs()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2 });
        var page = ShownPage.Showing();
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        await Renamed(schooner.Id, "Bowdoin");
        await Renamed(schooner.Id, "Bluenose");

        var copy = new Schooner.UpdateRequest { Name = "Mine", Masts = 2, Version = request.Version };
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, copy, Token)));
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, copy, Token)));
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, new RowVersion(1), request, Token)));
        request.Version = new RowVersion(2);
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, request, Token)));

        Assert.Empty(page.Refusals);
        Assert.Equal("Bluenose", (await database.Load<Schooner>(schooner.Id, Token))!.Name);
    }

    [Fact]
    public async Task A_version_given_beside_the_request_leaves_the_callers_request_as_it_was_read()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2 });
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        await Renamed(schooner.Id, "Bowdoin");

        request.Name = "Mine";
        await Schooner.Update(schooner.Id, new RowVersion(2), request, Token);

        Assert.Equal(new RowVersion(1), request.Version);
        Assert.Equal("Mine", (await database.Load<Schooner>(schooner.Id, Token))!.Name);
    }

    [Fact]
    public async Task A_request_whose_version_is_taken_away_is_saved_over_what_is_stored()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2 });
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        await Renamed(schooner.Id, "Bowdoin");

        (request.Name, request.Version) = ("Mine", null);
        await Schooner.Update(schooner.Id, request, Token);

        Assert.Equal("Mine", (await database.Load<Schooner>(schooner.Id, Token))!.Name);
    }

    [Fact]
    public async Task A_row_somebody_else_changed_is_told_to_a_reader_who_changed_the_name()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2, Hogsheads = [new() { Litres = 100 }] });
        var page = ShownPage.Showing();
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        var theirs = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        theirs.Hogsheads[0].Litres = 250;
        await Schooner.Update(schooner.Id, theirs, Token);

        request.Name = "Mine";
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, request, Token)));

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal(("Bluenose", 250), (stored.Name, Assert.Single(stored.Hogsheads).Litres));
    }

    // Written in the page's call, so read off nothing: what is judged is the version the page showed, whichever member moved.
    [Fact]
    public async Task One_member_written_on_a_page_over_somebody_elses_save_of_another_is_told_once_and_then_keeps_theirs()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Bluenose", Masts = 2 });
        var page = ShownPage.Showing(schooner.Id, schooner.Version);
        await Schooner.Update(schooner.Id, new() { Motto = "Onward" }, Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, new() { Name = "Mine" }, Token)));
        var kept = (await database.Load<Schooner>(schooner.Id, Token))!;
        var (_, told) = Assert.Single(page.Refusals);
        var again = ShownPage.Showing(schooner.Id, told!.Value);
        await OnPage(again, () => Schooner.Update(schooner.Id, new() { Name = "Mine" }, Token));

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal((true, ShownWrites.Message, "Bluenose"), (refused.Reread, refused.Sentence, kept.Name));
        Assert.Equal(("Mine", "Onward", 2, new RowVersion(3)), (stored.Name, stored.Motto, stored.Masts, stored.Version));
    }

    [Fact]
    public async Task A_list_written_on_a_page_removes_no_row_somebody_else_added_since()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Bluenose", Masts = 2, Hogsheads = [new() { Litres = 100 }] });
        var page = ShownPage.Showing(schooner.Id, schooner.Version);
        var row = Assert.Single(schooner.Hogsheads).Id;
        await Schooner.Update(schooner.Id, new() { Hogsheads = [new() { Id = row }, new() { Litres = 250 }] }, Token);

        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, new() { Hogsheads = [new() { Id = row, Litres = 90 }] }, Token)));

        Assert.Equal([100, 250], (await database.Load<Schooner>(schooner.Id, Token))!.Hogsheads.Select(static h => h.Litres).Order());
    }

    // The aggregate in hand gives its version, so a save since is refused whatever it changed. With neither a page nor a version,
    // only what is written is: theirs, saved since the caller last looked, stays.
    [Fact]
    public async Task One_member_written_off_any_page_leaves_what_somebody_else_saved_and_the_aggregate_in_hand_is_refused()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Bluenose", Masts = 2 });
        await Schooner.Update(schooner.Id, new() { Motto = "Onward" }, Token);

        await Assert.ThrowsAsync<Stale>(() => Schooner.Update(schooner, new() { Name = "Mine" }, Token));
        await Schooner.Update(schooner.Id, new() { Name = "Mine" }, Token);

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal(("Mine", "Onward", 2), (stored.Name, stored.Motto, stored.Masts));
    }

    [Fact]
    public async Task A_page_that_saved_a_request_saves_it_again_but_never_adds_its_new_row_twice()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2 });
        var page = ShownPage.Showing();
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);

        request.Name = "First";
        await OnPage(page, () => Schooner.Update(schooner.Id, request, Token));
        request.Hogsheads.Add(new() { Litres = 100 });
        await OnPage(page, () => Schooner.Update(schooner.Id, request, Token));
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, request, Token)));
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Schooner.Update(schooner.Id, request, Token)));

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal(("First", 1), (stored.Name, stored.Hogsheads.Count));
    }

    [Fact]
    public async Task What_a_steps_request_cannot_be_read_counts_as_changed_only_once_the_reader_gave_it()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = Convoy.Assembled("North");
        await convoy.Save(cancellationToken: Token);
        var page = ShownPage.Showing();
        var untouched = await Convoy.RestRequest.Of(convoy.Id, Token);
        var given = await Convoy.RestRequest.Of(convoy.Id, Token);
        await Convoy.Charge(convoy.Id, 5m, null, Token);

        await OnPage(page, () => Convoy.Rest(convoy.Id, untouched, Token));
        given.From = new DateOnly(2026, 12, 28);
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Convoy.Rest(convoy.Id, given, Token)));
        var afterTheRefusal = (await database.Load<Convoy>(convoy.Id, Token))!.RestDays;
        await OnPage(page, () => Convoy.Rest(convoy.Id, given, Token));

        Assert.Equal((2, 3), (afterTheRefusal, (await database.Load<Convoy>(convoy.Id, Token))!.RestDays));
    }

    [Fact]
    public async Task What_the_page_sets_on_a_request_it_read_hides_no_save_somebody_else_made_of_it()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var page = ShownPage.Showing();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        request.Name = "Mine";
        await Galleon.Update(id, "Theirs", Token);

        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, request, Token)));

        Assert.Equal("Theirs", (await database.Load<Galleon>(id, Token))!.Name);
    }

    [Fact]
    public async Task What_somebody_else_saved_is_told_even_when_the_reader_typed_the_same()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var page = ShownPage.Showing();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Update(id, "The same", Token);

        request.Name = "The same";
        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, request, Token)));

        Assert.Equal(ShownWrites.Message, refused.Sentence);
        Assert.Empty(page.Saves);
    }

    [Fact]
    public async Task A_galleon_saved_again_after_the_reader_was_told_is_told_again()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var page = ShownPage.Showing();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Update(id, "Theirs", Token);
        request.Name = "Mine";
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, request, Token)));

        await Galleon.Update(id, "Theirs, again", Token);
        await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, request, Token)));

        Assert.Equal("Theirs, again", (await database.Load<Galleon>(id, Token))!.Name);
        Assert.Equal(2, page.Refusals.Count);
    }

    [Fact]
    public async Task A_galleon_deleted_meanwhile_is_said_to_be_at_every_press()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await MadeGalleon();
        var page = ShownPage.Showing();
        var request = await Galleon.UpdateRequest.Of(id, Token);
        await Galleon.Delete(id, Token);

        var first = await Assert.ThrowsAsync<RowMissing>(() => OnPage(page, () => Galleon.Update(id, request, Token)));
        var second = await Assert.ThrowsAsync<RowMissing>(() => OnPage(page, () => Galleon.Update(id, request, Token)));

        Assert.Equal((ShownWrites.DeletedMeanwhileMessage, ShownWrites.DeletedMeanwhileMessage), (first.Sentence, second.Sentence));
        Assert.Equal([(id, (RowVersion?)null), (id, null)], page.Refusals);
    }

    [Fact]
    public async Task A_refusal_caught_inside_the_apps_transaction_moves_the_request_on_only_once_the_rest_is_committed()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new Schooner.CreateRequest { Name = "Bluenose", Masts = 2 });
        var page = ShownPage.Showing();
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        await Renamed(schooner.Id, "Bowdoin");
        request.Name = "Mine";
        RowVersion? inside = null;

        await OnPage(page, () => Db.Transaction(async () =>
        {
            await Assert.ThrowsAsync<Stale>(() => Schooner.Update(schooner.Id, request, Token));
            inside = request.Version;
        }));
        var after = request.Version;
        await OnPage(page, () => Schooner.Update(schooner.Id, request, Token));

        Assert.Equal((new RowVersion(1), new RowVersion(2)), (inside, after));
        Assert.Equal("Mine", (await database.Load<Schooner>(schooner.Id, Token))!.Name);
    }

    private static async Task Renamed(Guid id, string name)
    {
        var request = await Schooner.UpdateRequest.Of(id, Token);
        request.Name = name;
        await Schooner.Update(id, request, Token);
    }

    // The galleon's Update is the quartermaster's (CrudModels).
    private static ClaimsPrincipal Quartermaster() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Quartermaster")], "Test"));

    private static async Task<Guid> MadeGalleon()
    {
        var galleon = Galleon.Built("Revenge", 12);
        await galleon.Save(cancellationToken: Token);
        return galleon.Id;
    }

    private static async Task OnPage(ShownPage page, Func<Task> write)
    {
        using (ShownPage.Use(page))
        {
            await write();
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
