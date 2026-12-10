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
}

/// <summary>
///     A form over one operation edits a list the aggregate writes through its own verbs: on save each row is told
///     apart from the children as the form read them, and only what moved calls its verb — all in the operation's save.
/// </summary>
[Collection(RowVerbsCollection.Name)]
public sealed class UiRowVerbsTests : IDisposable
{
    private const string At = "/ui-row-verbs";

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

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    // Wine 1, Olives 2, Dates 3, stored in that order, and the page set to show it; the verbs it took forgotten.
    private static async Task<Manifest> StowedAsync()
    {
        var manifest = await Manifest.Create("Argo", TestContext.Current.CancellationToken);
        manifest.AddItem("Wine", 1);
        manifest.AddItem("Olives", 2);
        manifest.AddItem("Dates", 3);
        await manifest.Save(cancellationToken: TestContext.Current.CancellationToken);
        RowVerbsPage.Shown = manifest.Id;
        ManifestLog.Called.Clear();
        return await Manifest.Find(manifest.Id, cancellationToken: TestContext.Current.CancellationToken);
    }
}

/// <summary>The row-verbs page reads a static id and the manifest logs to a static list: its tests run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RowVerbsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "row-verbs";
}
