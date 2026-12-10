using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

/// <summary>
///     A manifest's rename, its items edited as rows of the same form — written through <c>AddItem</c>,
///     <c>ChangeItem</c> and <c>RemoveItem</c>, as the generated <c>Form.For(Manifest.Rename, id)</c> finds them.
/// </summary>
[Route("/ui-row-verbs")]
public sealed partial class RowVerbsPage : Component
{
    /// <summary>The manifest the form is over.</summary>
    public static int Shown { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Form.For(Manifest.Rename, Shown)[f => [
                Refused(),
                Ui.Input.Bind(() => f.Ship).Id("ship"),
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Cargo"], Ui.TableColumn["Crates"], Ui.TableColumn[""]],
                    Ui.TableRows[f.Items.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Cargo).Id("cargo-" + i), Ui.Error.For(() => row.Cargo).Id("cargo-error-" + i)],
                        Ui.TableCell[Ui.Input.Bind(() => row.Crates).Id("crates-" + i), Ui.Error.For(() => row.Crates).Id("crates-error-" + i)],
                        Ui.TableCell[Ui.Button.Ghost.Sm.Id("remove-" + i).OnClick(() => f.Items.Remove(row))["Remove"]]
                    ])]
                ],
                Ui.Button.Id("add").OnClick(() => f.Items.Add(new()))["Add an item"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];

    /// <summary>What is refused about the whole form, at its top: what names no field.</summary>
    internal static Component Refused() =>
        Validation.Summary.Template(entries => Ul.Id("refused")[entries.Where(e => e.Field.Length == 0).Select(e => Li.Key(e.Message)[e.Message])]);
}

/// <summary>A log signed on a form whose entries are rows written through <c>AddEntry</c> alone.</summary>
[Route("/ui-row-verbs-log")]
public sealed partial class LogbookPage : Component
{
    /// <summary>The log the form is over.</summary>
    public static int Shown { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Form.For(Logbook.Sign, Shown)[f => [
                RowVerbsPage.Refused(),
                Ui.Input.Bind(() => f.Signer).Id("signer"),
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Text"], Ui.TableColumn[""]],
                    Ui.TableRows[f.Entries.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[Ui.Input.Bind(() => row.Text).Id("text-" + i), Ui.Error.For(() => row.Text).Id("text-error-" + i)],
                        Ui.TableCell[Ui.Button.Ghost.Sm.Id("remove-" + i).OnClick(() => f.Entries.Remove(row))["Remove"]]
                    ])]
                ],
                Ui.Button.Id("add").OnClick(() => f.Entries.Add(new()))["Add an entry"],
                Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Save"],
            ]]
        ];
}

/// <summary>
///     A form over one operation edits a list the aggregate writes through its own verbs: on save each row is told
///     apart from the children as the form read them, and only what moved calls its verb — all in the operation's save.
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
        await page.On("#cargo-2").Change("Figs");
        await page.On("#crates-2").Change("4");
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["remove Dates", "change Olives", "add Figs"], ManifestLog.Called);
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
        Assert.Contains(Manifest.Unlucky, page.TextOf("#crates-error-1"), StringComparison.Ordinal);
        Assert.True(page.Exists("#crates-error-0.hidden"));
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

        Assert.Contains("cannot be changed", page.TextOf("#cargo-error-0"), StringComparison.Ordinal);
        Assert.Empty(ManifestLog.Called);
    }

    [Fact]
    public async Task A_refused_remove_is_said_about_the_whole_form_and_nothing_of_the_save_is_written()
    {
        await using var database = await StartAsync();
        var manifest = await StowedAsync("Ballast");
        var page = Page.Visit(At);

        await page.On("#ship").Change("Argo II");
        await page.On("#crates-0").Change("7");
        await page.On("#remove-3").Click();
        await page.On("form").Submit();

        var stored = await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(Manifest.Ballast, page.TextOf("#refused"), StringComparison.Ordinal);
        Assert.Equal("Argo", stored.Ship);
        Assert.Equal(4, stored.Items.Count);
        Assert.Equal(1, stored.Items.Single(static i => i.Cargo == "Wine").Crates);
        Assert.Equal(manifest.Version, stored.Version);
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
        Assert.Contains(Manifest.Unlucky, page.TextOf("#crates-error-0"), StringComparison.Ordinal);
        Assert.Contains(Manifest.Unlucky, page.TextOf("#cargo-error-3"), StringComparison.Ordinal);
        Assert.True(page.Exists("#crates-error-2.hidden"));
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
    public async Task With_no_remove_verb_a_row_taken_away_is_refused_about_the_whole_form()
    {
        await using var database = await StartAsync();
        var log = await LoggedAsync();
        var page = Page.Visit(LogAt);

        await page.On("#signer").Change("Jason");
        await page.On("#remove-0").Click();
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
        Assert.Contains("cannot be changed", page.TextOf("#text-error-1"), StringComparison.Ordinal);
        Assert.True(page.Exists("#text-error-0.hidden"));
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
