using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Rask.Core;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

/// <summary>The crew as a list whose row menu deletes through the generated entry.</summary>
public sealed partial class ExtendedOpenerCrewList(IReadOnlyList<(int Id, string Name)> rows) : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Table[Ui.TableRows[rows.Select(row => Ui.TableRow.Key(row.Id)[
            Ui.TableCell[row.Name],
            Ui.RowActions.Remove(() => Crew.Delete(row.Id, version: null), "Delete crew member")
        ])]];
}

/// <summary>
///     An app that extends its openers — <c>public void Update(UpdateRequest r) { …; base.Update(r); }</c>,
///     <c>public new void Delete() { …; base.Delete(); }</c> — has them run on every path Rask writes by: the generated
///     entries, the editor's save and Delete, and a row menu's delete. Rask calls the concrete type's public members,
///     never the base's.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class ExtendedOpenerPathsTests : IDisposable
{
    private const string List = "/ui-aggregate-editor/crew";

    private readonly InMemorySqlite _store = new();

    public ExtendedOpenerPathsTests() => AggregateEditorCrewPage.Said = null;

    public void Dispose() => _store.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_Update_and_Delete_entries_run_the_extended_openers()
    {
        await using var database = await StartAsync();
        var crew = await Crew.Create(new() { Name = "Hopper" }, Token);

        var renamed = await Crew.Update(crew.Id, crew.Version, new() { Name = "Grace Hopper" }, Token);
        await Crew.Delete(renamed.Id, renamed.Version, Token);

        Assert.Contains("update Grace Hopper", Crew.Opened);
        Assert.Contains("delete Grace Hopper", Crew.Opened);
        Assert.Equal(0, await database.Context.Set<Crew>().CountAsync(Token));
    }

    [Fact]
    public async Task The_editors_save_runs_the_extended_Update()
    {
        await using var database = await StartAsync();
        var crew = await Crew.Create(new() { Name = "Lovelace" }, Token);
        var page = Rendered.Visit($"{List}/{crew.Id}/edit");

        await page.On("#name").Change("Ada Lovelace (editor)");
        await page.On("form").Submit();

        Assert.Contains("update Ada Lovelace (editor)", Crew.Opened);
        Assert.Equal("saved Ada Lovelace (editor)", AggregateEditorCrewPage.Said);
    }

    [Fact]
    public async Task The_editors_Delete_runs_the_extended_Delete()
    {
        await using var database = await StartAsync();
        var crew = await Crew.Create(new() { Name = "Babbage (editor)" }, Token);
        // The editor asks before it deletes: the page's runtime answers yes.
        using var services = new ServiceCollection().AddSingleton<IJSRuntime>(new SayingYes()).BuildServiceProvider();
        var page = Rendered.Visit($"{List}/{crew.Id}/edit", services);

        await page.On("#editor-delete").Click();

        Assert.Contains("delete Babbage (editor)", Crew.Opened);
        Assert.Equal("deleted", AggregateEditorCrewPage.Said);
        Assert.Equal(0, await database.Context.Set<Crew>().CountAsync(Token));
    }

    [Fact]
    public async Task A_row_menus_delete_runs_the_extended_Delete()
    {
        await using var database = await StartAsync();
        var crew = await Crew.Create(new() { Name = "Turing (row)" }, Token);
        var page = Rendered.Render(new ExtendedOpenerCrewList([(crew.Id, crew.Name)]));

        await page.On("tr:has-text(\"Turing (row)\") [data-rask-key=\"remove\"][role=\"menuitem\"]").Click();

        Assert.Contains("delete Turing (row)", Crew.Opened);
        Assert.Equal(0, await database.Context.Set<Crew>().CountAsync(Token));
    }

    // The page's runtime: Ui.Confirm.Ask is answered yes, anything else nothing.
    private sealed class SayingYes : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(string.Equals(identifier, "__raskConfirm.ask", StringComparison.Ordinal) ? (TValue)(object)(bool?)true : default!);
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
}
