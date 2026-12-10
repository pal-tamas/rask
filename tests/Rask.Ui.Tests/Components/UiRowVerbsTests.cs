using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

/// <summary>
///     A manifest's rename, its items edited as rows of the same request — <c>Manifest.RenameRequest.Items</c>, written
///     through <c>AddItem</c>, <c>ChangeItem</c> and <c>RemoveItem</c> by <c>Manifest.Rename(id, request)</c>.
/// </summary>
[Route("/ui-row-verbs")]
public sealed partial class RowVerbsPage : Component
{
    /// <summary>The manifest the form is over.</summary>
    public static int Shown { get; set; }

    private Query<Manifest.RenameRequest> Model => Query(() => Manifest.RenameRequest.Of(Shown));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(Model).OnSubmit(r => Manifest.Rename(Shown, r))[f => [
                Refused(),
                Ui.Input.Bind(() => f.Ship).Id("ship"),
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Cargo"], Ui.TableColumn["Crates"], Ui.TableColumn[""]],
                    Ui.TableRows[f.Items.Select((row, i) => Ui.TableRow.Key(i).Id("item-" + i).Class(row.IsRemoved ? "line-through" : null)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Cargo).Id("cargo-" + i)],
                        Ui.TableCell[Ui.Input.Bind(() => row.Crates).Id("crates-" + i)],
                        Ui.TableCell[
                            row.IsRemoved
                                ? Ui.Button.Ghost.Sm.Id("undo-" + i).OnClick(row.Undo)["Undo"]
                                : Ui.Button.Ghost.Sm.Id("remove-" + i).OnClick(row.Remove)["Remove"],
                            Ui.Button.Ghost.Sm.Id("take-out-" + i).OnClick(() => f.Items.Remove(row))["Take out"]
                        ]
                    ])]
                ],
                Ui.Button.Id("add").OnClick(f.Items.Add)["Add an item"],
                Ui.Button.Id("reread").OnClick(() => Model.Reload())["Re-read"],
                Ui.Button.Id("replace").OnClick(() => f.Items = [])["Start over"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    /// <summary>What is refused about the whole form, at its top: what names no field.</summary>
    internal static Component Refused() =>
        Validation.Summary.Template(entries => Ul.Id("refused")[entries.Where(e => e.Field.Length == 0).Select(e => Li.Key(e.Message)[e.Message])]);
}

/// <summary>The rows drawn as the docs draw them: a plain Select over <c>r.Items</c>, no index, no ids, no error written.</summary>
[Route("/ui-row-verbs-plain")]
public sealed partial class PlainRowsPage : Component
{
    private Query<Manifest.RenameRequest> Model => Query(() => Manifest.RenameRequest.Of(RowVerbsPage.Shown));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(Model).OnSubmit(r => Manifest.Rename(RowVerbsPage.Shown, r))[r => [
                Ui.Field.Bind(() => r.Ship),
                ..r.Items.Select(row => Div.Key(row).Class("item").Data("cargo", row.Cargo)[
                    Ui.Input.Bind(() => row.Cargo),
                    Ui.Input.Bind(() => row.Crates),
                    Ui.Button.OnClick(row.Remove)["Remove"]
                ]),
                Ui.Button.Id("add").OnClick(r.Items.Add)["Add"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];
}

/// <summary>A manifest docked through a form that draws no rows: its request's <c>Items</c> are there, untouched.</summary>
[Route("/ui-row-verbs-dock")]
public sealed partial class DockPage : Component
{
    private Query<Manifest.DockRequest> Model => Query(() => Manifest.DockRequest.Of(RowVerbsPage.Shown));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(Model).OnSubmit(r => Manifest.Dock(RowVerbsPage.Shown, r))[_ => [
                RowVerbsPage.Refused(),
                Ui.Button.Id("dock").Type(Ui.ButtonType.Submit)["Dock"],
            ]]
        ];
}

/// <summary>A log signed on a form whose entries are rows written through <c>AddEntry</c> alone.</summary>
[Route("/ui-row-verbs-log")]
public sealed partial class LogbookPage : Component
{
    /// <summary>The log the form is over.</summary>
    public static int Shown { get; set; }

    private Query<Logbook.SignRequest> Model => Query(() => Logbook.SignRequest.Of(Shown));

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Form.Model(Model).OnSubmit(r => Logbook.Sign(Shown, r))[f => [
                RowVerbsPage.Refused(),
                Ui.Input.Bind(() => f.Signer).Id("signer"),
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Text"], Ui.TableColumn[""]],
                    Ui.TableRows[f.Entries.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Text).Id("text-" + i)],
                        Ui.TableCell[
                            Ui.Button.Ghost.Sm.Id("remove-" + i).OnClick(row.Remove)["Remove"],
                            Ui.Button.Ghost.Sm.Id("take-out-" + i).OnClick(() => f.Entries.Remove(row))["Take out"]
                        ]
                    ])]
                ],
                Ui.Button.Id("add").OnClick(f.Entries.Add)["Add an entry"],
                Ui.Button.Id("replace").OnClick(() => f.Entries = [])["Start over"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];
}

/// <summary>
///     The request of one operation holds a list the aggregate writes through its own verbs: on save each row is told
///     apart from the children the aggregate holds, and only what moved calls its verb — all in the operation's save.
/// </summary>
[Collection(RowVerbsCollection.Name)]
public sealed class UiRowVerbsTests : IDisposable
{
    private const string At = "/ui-row-verbs";

    private const string LogAt = "/ui-row-verbs-log";

    private readonly InMemorySqlite _store = new();

    public UiRowVerbsTests() => ManifestLog.Called.Clear();

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task A_row_added_one_changed_and_one_removed_call_their_verbs_in_the_one_save_of_the_operation()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#crates-1").Change("5");
        await page.On("#remove-2").Click();
        await page.On("#add").Click();
        await page.On("#cargo-3").Change("Figs");
        await page.On("#crates-3").Change("4");
        await page.On("form").Submit();

        // Removes first, then adds, then changes.
        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Dates", "add Figs", "change Olives"], ManifestLog.Called);
        Assert.Equal("Argo II", stored.Ship);
        Assert.Equal(["Figs 4", "Olives 5", "Wine 1"], stored.Items.Select(static i => i.Cargo + " " + i.Crates).Order(StringComparer.Ordinal));
        Assert.Equal(manifest.Version + 1, stored.Version);
    }

    [Fact]
    public async Task A_verbs_refusal_is_told_under_its_row_and_nothing_of_the_save_is_written()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#crates-1").Change("13");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Unlucky, page.TextOf("#crates-1-error"), StringComparison.Ordinal);
        Assert.True(page.Exists("#crates-0-error.hidden"));
        Assert.Equal("Argo", stored.Ship);
        Assert.Equal(manifest.Version, stored.Version);
    }

    [Fact]
    public async Task Rows_nothing_moved_in_call_no_verb()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.Equal("Argo II", stored.Ship);
        Assert.Equal(3, stored.Items.Count);
    }

    [Fact]
    public async Task A_member_the_change_verb_does_not_take_is_refused_under_its_row_when_it_moved()
    {
        await using var database = await StartAsync();
        await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#cargo-0").Change("Grapes");
        await page.On("form").Submit();

        Assert.Contains("cannot be changed", page.TextOf("#cargo-0-error"), StringComparison.Ordinal);
        Assert.Empty(ManifestLog.Called);
    }

    [Fact]
    public async Task A_stored_row_taken_out_with_the_lists_Remove_stays_marked_removed_and_is_refused_under_it()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync("Ballast");
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#take-out-3").Click();
        Assert.True(page.Exists("#undo-3"));
        Assert.True(page.Exists("#item-3.line-through"));
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Ballast, page.TextOf("#cargo-3-error"), StringComparison.Ordinal);
        Assert.Equal("Argo", stored.Ship);
        Assert.Equal(4, stored.Items.Count);
        Assert.Equal(manifest.Version, stored.Version);
    }

    [Fact]
    public async Task A_list_set_over_whole_takes_away_each_child_no_row_names_and_a_refused_remove_is_said_about_the_whole_form()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync("Ballast");
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#replace").Click();
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Ballast, page.TextOf("#refused"), StringComparison.Ordinal);
        Assert.Equal("Argo", stored.Ship);
        Assert.Equal(4, stored.Items.Count);
        Assert.Equal(manifest.Version, stored.Version);
    }

    [Fact]
    public async Task A_row_marked_removed_stays_drawn_struck_through_and_its_refused_remove_is_told_under_it()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync("Ballast");
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#remove-3").Click();

        Assert.True(page.Exists("#item-3.line-through"));
        Assert.True(page.Exists("#undo-3"));
        Assert.True(page.Exists("#crates-3[readonly]"));
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Ballast, page.TextOf("#cargo-3-error"), StringComparison.Ordinal);
        Assert.Empty(page.TextOf("#refused"));
        Assert.Equal("Argo", stored.Ship);
        Assert.Equal(4, stored.Items.Count);
    }

    [Fact]
    public async Task A_row_marked_removed_and_undone_calls_nothing()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#remove-1").Click();
        await page.On("#undo-1").Click();

        Assert.False(page.Exists("#item-1.line-through"));
        Assert.False(page.Exists("#crates-1[readonly]"));
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.Equal(3, stored.Items.Count);
    }

    [Fact]
    public async Task A_re_read_keeps_a_row_marked_removed()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#remove-2").Click();
        await page.On("#reread").Click();

        Assert.True(page.Exists("#undo-2"));
        Assert.True(page.Exists("#item-2.line-through"));
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Dates"], ManifestLog.Called);
        Assert.Equal(2, stored.Items.Count);
    }

    [Fact]
    public async Task A_re_read_keeps_a_row_added_and_a_row_brought_back()
    {
        await using var database = await StartAsync();
        await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#add").Click();
        await page.On("#reread").Click();
        Assert.True(page.Exists("#cargo-3"));

        var other = Page.Visit(At);
        await other.On("#remove-0").Click();
        await other.On("#undo-0").Click();
        await other.On("#reread").Click();
        Assert.True(other.Exists("#remove-0"));
        Assert.Contains("Someone changed this meanwhile.", other.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_of_rows_nothing_touched_replaces_them_quietly()
    {
        await using var database = await StartAsync();
        await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#reread").Click();

        Assert.DoesNotContain("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
        Assert.True(page.Exists("#remove-2"));
    }

    [Fact]
    public async Task A_saved_rows_member_no_verb_changes_is_drawn_read_only_and_a_new_rows_is_not()
    {
        await using var database = await StartAsync();
        await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#add").Click();

        Assert.True(page.Exists("#cargo-0[readonly]"));
        Assert.False(page.Exists("#crates-0[readonly]"));
        Assert.False(page.Exists("#cargo-3[readonly]"));
        Assert.False(page.Exists("#crates-3[readonly]"));
    }

    [Fact]
    public async Task A_form_that_draws_no_rows_calls_no_verb()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit("/ui-row-verbs-dock");

        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.True(stored.Docked);
        Assert.Equal(3, stored.Items.Count);
        Assert.Equal(manifest.Version + 1, stored.Version);
    }

    [Fact]
    public async Task Rows_drawn_with_a_plain_Select_post_under_their_place_and_say_their_refusal_under_the_field()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit("/ui-row-verbs-plain");

        Assert.True(page.Exists("input[name='Items[1].Crates']"));
        Assert.True(page.Exists("input[name='Items[0].Cargo'][readonly]"));
        await page.On("input[name='Items[1].Crates']").Change("13");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(page.Exists("input[name='Items[1].Crates'][aria-invalid='true']"));
        Assert.False(page.Exists("input[name='Items[0].Crates'][aria-invalid='true']"));
        Assert.False(page.Exists("input[name='Items[2].Crates'][aria-invalid='true']"));
        Assert.Contains(Manifest.Unlucky, page.TextOf(".item[data-cargo='Olives']"), StringComparison.Ordinal);
        Assert.DoesNotContain(Manifest.Unlucky, page.TextOf(".item[data-cargo='Wine']"), StringComparison.Ordinal);
        Assert.Equal(manifest.Version, stored.Version);
    }

    [Fact]
    public async Task Rows_drawn_with_a_plain_Select_are_added_through_the_lists_Add_and_removed_through_the_rows_Remove()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit("/ui-row-verbs-plain");

        await page.On(".item[data-cargo='Wine'] button").Click();
        await page.On("#add").Click();
        await page.On("input[name='Items[3].Cargo']").Change("Figs");
        await page.On("input[name='Items[3].Crates']").Change("4");
        await page.On("input[name='Items[2].Crates']").Change("7");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Wine", "add Figs", "change Dates"], ManifestLog.Called);
        Assert.Equal(["Dates 7", "Figs 4", "Olives 2"], stored.Items.Select(static i => i.Cargo + " " + i.Crates).Order(StringComparer.Ordinal));
        Assert.Equal(manifest.Version + 1, stored.Version);
    }

    [Fact]
    public async Task A_request_read_with_Of_whose_rows_nothing_touched_calls_no_verb()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = await Manifest.RenameRequest.Of(manifest.Id, TestContext.Current.CancellationToken);

        Assert.Equal(["Wine", "Olives", "Dates"], request.Items.Select(static i => i.Cargo));
        Assert.All(request.Items, static i => Assert.NotNull(i.Id));
        request.Ship = "Argo II";
        await Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.Equal("Argo II", stored.Ship);
        Assert.Equal(3, stored.Items.Count);
    }

    [Fact]
    public async Task A_request_made_by_hand_that_never_names_a_row_calls_no_verb_and_takes_nothing_away()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();

        await Manifest.Rename(manifest.Id, new Manifest.RenameRequest { Ship = "Argo II" }, TestContext.Current.CancellationToken);
        await Manifest.Dock(manifest.Id, new Manifest.DockRequest(), TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.Equal("Argo II", stored.Ship);
        Assert.True(stored.Docked);
        Assert.Equal(3, stored.Items.Count);
    }

    [Fact]
    public async Task The_lists_Remove_marks_a_stored_row_removed_and_drops_a_new_one()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = await Manifest.RenameRequest.Of(manifest.Id, TestContext.Current.CancellationToken);
        Assert.False(((Rask.Core.Forms.IRowEdits)request).HasRowEdits);

        request.Items.Add();
        var added = request.Items[3];
        Assert.True(request.Items.Remove(added));
        Assert.True(request.Items.Remove(request.Items[1]));

        Assert.True(((Rask.Core.Forms.IRowEdits)request).HasRowEdits);
        Assert.Equal(3, request.Items.Count);
        Assert.True(request.Items[1].IsRemoved);
        await Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Olives"], ManifestLog.Called);
        Assert.Equal(["Dates", "Wine"], stored.Items.Select(static i => i.Cargo).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_lists_Clear_marks_every_stored_row_removed_and_drops_the_new_ones()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = await Manifest.RenameRequest.Of(manifest.Id, TestContext.Current.CancellationToken);
        request.Items.Add();

        request.Items.Clear();

        Assert.Equal(3, request.Items.Count);
        Assert.All(request.Items, static i => Assert.True(i.IsRemoved));
        Assert.True(((Rask.Core.Forms.IRowEdits)request).HasRowEdits);
        await Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Dates", "remove Olives", "remove Wine"], ManifestLog.Called.Order(StringComparer.Ordinal));
        Assert.Empty(stored.Items);
    }

    [Fact]
    public async Task A_row_set_over_a_stored_one_keeps_it_marked_removed_and_adds_the_new_one_after_it()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = await Manifest.RenameRequest.Of(manifest.Id, TestContext.Current.CancellationToken);

        request.Items[0] = new Manifest.RenameRequest.ItemsRow { Cargo = "Figs", Crates = 4 };

        Assert.Equal(4, request.Items.Count);
        Assert.True(request.Items[0].IsRemoved);
        Assert.Equal("Figs", request.Items[1].Cargo);
        request.Items[1] = new Manifest.RenameRequest.ItemsRow { Cargo = "Honey", Crates = 5 };
        Assert.Equal(4, request.Items.Count);
        await Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Wine", "add Honey"], ManifestLog.Called);
        Assert.Equal(["Dates", "Honey", "Olives"], stored.Items.Select(static i => i.Cargo).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_request_made_by_hand_adds_the_rows_it_holds()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = new Manifest.RenameRequest { Ship = "Argo II" };
        request.Items.Add();
        request.Items[0].Cargo = "Figs";
        request.Items[0].Crates = 4;

        await Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken);

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["add Figs"], ManifestLog.Called);
        Assert.Equal(4, stored.Items.Count);
    }

    [Fact]
    public async Task A_refused_row_of_a_request_is_thrown_under_its_place()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var request = await Manifest.RenameRequest.Of(manifest.Id, TestContext.Current.CancellationToken);
        request.Items[1].Crates = 13;

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Manifest.Rename(manifest.Id, request, TestContext.Current.CancellationToken));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Items[1].Crates"], failure.Fields);
        Assert.Equal(Manifest.Unlucky, failure.Message);
        Assert.Equal(manifest.Version, (await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken)).Version);
    }

    [Fact]
    public async Task Every_refused_row_is_told_at_once_under_its_own_row()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#crates-0").Change("13");
        await page.On("#crates-2").Change("6");
        await page.On("#add").Click();
        await page.On("#cargo-3").Change("Figs");
        await page.On("#crates-3").Change("13");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Unlucky, page.TextOf("#crates-0-error"), StringComparison.Ordinal);
        Assert.Contains(Manifest.Unlucky, page.TextOf("#cargo-3-error"), StringComparison.Ordinal);
        Assert.True(page.Exists("#crates-2-error.hidden"));
        Assert.Equal(["Dates 3", "Olives 2", "Wine 1"], stored.Items.Select(static i => i.Cargo + " " + i.Crates).Order(StringComparer.Ordinal));
        Assert.Equal(manifest.Version, stored.Version);
    }

    [Fact]
    public async Task Every_row_taken_away_calls_the_remove_verb_and_leaves_the_list_empty()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#remove-2").Click();
        await page.On("#remove-1").Click();
        await page.On("#remove-0").Click();
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Dates", "remove Olives", "remove Wine"], ManifestLog.Called.Order(StringComparer.Ordinal));
        Assert.Empty(stored.Items);
        Assert.Equal(manifest.Version + 1, stored.Version);
    }

    [Fact]
    public async Task A_row_added_and_taken_away_again_before_the_save_calls_nothing()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#add").Click();
        await page.On("#cargo-3").Change("Figs");
        await page.On("#remove-3").Click();
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(ManifestLog.Called);
        Assert.Equal(3, stored.Items.Count);
    }

    [Fact]
    public async Task A_row_changed_and_changed_back_calls_no_verb()
    {
        await using var database = await StartAsync();
        await StowedAsync();
        var page = Page.Visit(At);

        await page.On("#crates-1").Change("9");
        await page.On("#crates-1").Change("2");
        await page.On("form").Submit();

        Assert.Empty(ManifestLog.Called);
    }

    [Fact]
    public async Task With_no_remove_verb_a_row_marked_removed_is_refused_under_it()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();
        var page = Page.Visit(LogAt);

        await page.On("#signer").Change("Jason");
        await page.On("#remove-0").Click();
        await page.On("form").Submit();

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("This row cannot be removed.", page.TextOf("#text-0-error"), StringComparison.Ordinal);
        Assert.Equal("Tiphys", stored.Signer);
        Assert.Equal(2, stored.Entries.Count);
    }

    [Fact]
    public async Task With_no_remove_verb_a_row_taken_out_with_the_lists_Remove_is_refused_under_it()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();
        var page = Page.Visit(LogAt);

        await page.On("#signer").Change("Jason");
        await page.On("#take-out-0").Click();
        await page.On("form").Submit();

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("This row cannot be removed.", page.TextOf("#text-0-error"), StringComparison.Ordinal);
        Assert.Equal("Tiphys", stored.Signer);
        Assert.Equal(2, stored.Entries.Count);
    }

    [Fact]
    public async Task With_no_remove_verb_a_list_set_over_whole_is_refused_about_the_whole_form()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();
        var page = Page.Visit(LogAt);

        await page.On("#signer").Change("Jason");
        await page.On("#replace").Click();
        await page.On("form").Submit();

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("cannot be removed", page.TextOf("#refused"), StringComparison.Ordinal);
        Assert.Equal("Tiphys", stored.Signer);
        Assert.Equal(2, stored.Entries.Count);
    }

    [Fact]
    public async Task With_no_change_verb_a_moved_row_is_refused_under_its_field()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();
        var page = Page.Visit(LogAt);

        await page.On("#text-1").Change("Calm seas");
        await page.On("form").Submit();

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("cannot be changed", page.TextOf("#text-1-error"), StringComparison.Ordinal);
        Assert.True(page.Exists("#text-0-error.hidden"));
        Assert.Equal("Storm", stored.Entries[1].Text);
    }

    [Fact]
    public async Task A_verb_under_its_own_Authorize_refuses_whom_its_rule_does_not_admit()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();

        using (Current.UsePrincipal(Signed("Sailor")))
        {
            var page = Page.Visit(LogAt);
            await page.On("#signer").Change("Jason");
            await page.On("#add").Click();
            await page.On("#text-2").Change("Land ho");
            await page.On("form").Submit();
        }

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Tiphys", stored.Signer);
        Assert.Equal(2, stored.Entries.Count);
        Assert.Equal(log.Version, stored.Version);
    }

    [Fact]
    public async Task An_awaited_verb_its_rule_admits_adds_the_row_in_the_one_save()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();

        using (Current.UsePrincipal(Signed(Logbook.Captain)))
        {
            var page = Page.Visit(LogAt);
            await page.On("#signer").Change("Jason");
            await page.On("#add").Click();
            await page.On("#text-2").Change("Land ho");
            await page.On("form").Submit();
        }

        var stored = await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Jason", stored.Signer);
        Assert.Equal(["Fair wind", "Storm", "Land ho"], stored.Entries.Select(static e => e.Text));
        Assert.Equal(log.Version + 1, stored.Version);
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    // Fair wind, Storm, signed by Tiphys, and the page set to show it.
    private static async Task<Logbook> LoggedAsync()
    {
        var log = await Logbook.Create("Tiphys", TestContext.Current.CancellationToken);
        await log.AddEntry("Fair wind");
        await log.AddEntry("Storm");
        await log.Save(cancellationToken: TestContext.Current.CancellationToken);
        LogbookPage.Shown = log.Id;
        return await Logbook.Find(log.Id, cancellationToken: TestContext.Current.CancellationToken);
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    // Wine 1, Olives 2, Dates 3 (then each of more, 9 crates), stored in that order, and the page set to show it; the verbs it took forgotten.
    private static async Task<Manifest> StowedAsync(params string[] more)
    {
        var manifest = await Manifest.Create("Argo", TestContext.Current.CancellationToken);
        manifest.AddItem("Wine", 1);
        manifest.AddItem("Olives", 2);
        manifest.AddItem("Dates", 3);
        foreach (var cargo in more)
        {
            manifest.AddItem(cargo, 9);
        }

        await manifest.Save(cancellationToken: TestContext.Current.CancellationToken);
        RowVerbsPage.Shown = manifest.Id;
        ManifestLog.Called.Clear();
        return await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
    }
}

/// <summary>The row-verbs pages read a static id and the manifest logs to a static list: its tests run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RowVerbsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "row-verbs";
}
