using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Data;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A delete that asks first (<c>.Confirm(…)</c> in <c>Ui.Confirm</c>), in two browser sessions over one real database:
///     what somebody else saved since this reader's form showed it is not deleted unseen — the first Yes is told — and the
///     dialog asks again on the second press, whose Yes deletes.
/// </summary>
/// <remarks>
///     What is judged changed is <c>StaleFormParityTests</c>' and <c>ShownVersionParityTests</c>', over every database. Only a
///     browser has the dialog that asks, twice, over a page the refusal drew again.
/// </remarks>
[Collection(OneDatabaseCollection.Name)]
public sealed class DeleteSavedElsewhereTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>, IAsyncLifetime
{
    private const string ToastDialog = "[data-ui-toast] [data-ui-toast-dialog]";
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string Refused = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-e2e-deleted-tugs-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _data = new ServiceCollection().AddRaskData().BuildServiceProvider();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync(Token);
        Db.Configure(Open);
    }

    public async ValueTask DisposeAsync()
    {
        Db.Reset();
        await _data.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_file);
    }

    [Fact]
    public async Task A_delete_confirmed_over_somebody_elses_save_is_told_once_and_the_second_confirmed_press_deletes()
    {
        var tug = await Moored();
        await using var session = await OpenAsync(tug.Id);
        await using var other = await session.Page.Context.Browser!.NewContextAsync();
        var (mine, theirs) = (session.Page, await other.NewPageAsync());
        await theirs.GotoAsync(session.BaseUrl + "/");
        await ReadyAsync(theirs);

        await session.StepAsync("somebody else renames it, and the first Yes is refused with what they saved kept", async () =>
        {
            await theirs.Locator("#name").FillAsync("Theirs");
            await theirs.ClickAsync("#save");
            await Expect(theirs.Locator("#saved")).ToHaveTextAsync("saved");

            await ConfirmAsync(mine);
            await Expect(mine.Locator(ToastDialog)).ToContainTextAsync(Refused);
            await Expect(mine.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Reload", Exact = true })).ToBeVisibleAsync();
            Assert.Equal("Theirs", (await Tug.Find(tug.Id, Token)).Name);
        });

        await session.StepAsync("the second press asks again and its Yes deletes", async () =>
        {
            await ConfirmAsync(mine);

            await Expect(mine.Locator("#deleted")).ToHaveTextAsync("deleted");
            Assert.Null(await Tug.FindOrDefault(tug.Id, Token));
        });
    }

    [Fact]
    public async Task A_delete_confirmed_after_a_job_wrote_what_the_page_never_shows_deletes_on_the_first_press()
    {
        var tug = await Moored();
        await using var session = await OpenAsync(tug.Id);
        var page = session.Page;

        await session.StepAsync("a job counts a tow, and the first Yes deletes with nothing said", async () =>
        {
            await Tug.Tow(tug.Id, Token);
            await ConfirmAsync(page);

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted");
            await Expect(page.Locator(ToastDialog)).ToHaveCountAsync(0);
            Assert.Null(await Tug.FindOrDefault(tug.Id, Token));
        });
    }

    [Fact]
    public async Task A_delete_by_id_confirmed_over_a_list_drawn_again_while_it_was_asked_is_told_once_and_the_second_deletes()
    {
        var tug = await Moored();
        await using var session = await HookSession.OpenAsync<ListedTugPage>(
            playwright, services: services => services.AddSingleton(new TugShown(tug.Id)), journey: nameof(DeleteSavedElsewhereTests) + ".List");
        var page = session.Page;
        await Expect(page.Locator("#name")).ToHaveTextAsync("Stored");

        await session.StepAsync("renamed and drawn behind the open question, and the first Yes is refused with the new name kept", async () =>
        {
            await page.ClickAsync("#delete");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            var request = await Tug.RenameRequest.Of(tug.Id, cancellationToken: Token);
            request.Name = "Theirs";
            await Tug.Rename(tug.Id, request, cancellationToken: Token);
            await Expect(page.Locator("#name")).ToHaveTextAsync("Theirs");
            await page.ClickAsync(Yes);

            await Expect(page.Locator(ToastDialog)).ToContainTextAsync(Refused);
            Assert.Equal("Theirs", (await Tug.Find(tug.Id, Token)).Name);
        });

        await session.StepAsync("the second press asks about the row as it is, and its Yes deletes", async () =>
        {
            await ConfirmAsync(page);

            await Expect(page.Locator("#name")).ToHaveCountAsync(0);
            Assert.Null(await Tug.FindOrDefault(tug.Id, Token));
        });
    }

    private static async Task ConfirmAsync(IPage page)
    {
        await page.ClickAsync("#delete");
        await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
        await page.ClickAsync(Yes);
        await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
    }

    private static async Task<Tug> Moored()
    {
        var tug = Tug.Named("Stored");
        await tug.Save(cancellationToken: Token);
        return tug;
    }

    private async Task<HookSession> OpenAsync(int id)
    {
        var session = await HookSession.OpenAsync<DeletedTugPage>(
            playwright, services: services => services.AddSingleton(new TugShown(id)), journey: nameof(DeleteSavedElsewhereTests));
        await ReadyAsync(session.Page);
        return session;
    }

    private static async Task ReadyAsync(IPage page)
    {
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
        await Expect(page.Locator("#name")).ToHaveValueAsync("Stored");
    }

    private TugDbContext Open() =>
        new(new DbContextOptionsBuilder<TugDbContext>().UseSqlite($"Data Source={_file}")
            .AddInterceptors(_data.GetServices<ISaveChangesInterceptor>()).Options);
}

/// <summary>A tug's form with a Delete that asks first, the dialog it asks in, and the toasts.</summary>
public sealed partial class DeletedTugPage(TugShown shown) : Component
{
    private bool _ready;
    private string _saved = "";
    private bool _deleted;

    private Query<Tug.RenameRequest> Model => Query(() => Tug.RenameRequest.Of(shown.Id));

    protected override Component? HeadAssets => Markup.Title["deleted elsewhere"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saved")[_saved],
        P.Id("deleted")[_deleted ? "deleted" : ""],
        _deleted
            ? null
            : Ui.Form.Model(Model).OnSubmit(Save)[r => [
                Ui.Input.Bind(() => r.Name).Label("Name").Id("name"),
                Button.Type(ButtonType.Submit).Id("save")["save"],
                Ui.Button.Danger.Id("delete").OnClick(Delete).Confirm("Delete the tug?")["Delete"]
            ]],
        Ui.Confirm,
        Ui.Toast
    ];

    private async Task Save(Tug.RenameRequest request)
    {
        await Tug.Rename(shown.Id, request);
        _saved = "saved";
    }

    private async Task Delete()
    {
        await Tug.Delete(shown.Id);
        _deleted = true;
    }
}

/// <summary>A list of one tug, read again with every save, whose Delete names it by its id alone.</summary>
public sealed partial class ListedTugPage(TugShown shown) : Component
{
    private Query<Tug?> Shown => Query(() => Tug.FindOrDefault(shown.Id));

    protected override Component? HeadAssets => Markup.Title["deleted off a list"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Shown.Data is { } tug
            ? Ul[Li.Key(tug.Id)[
                Span.Id("name")[tug.Name],
                Button.Id("delete").OnClick(() => Tug.Delete(shown.Id)).Confirm("Delete the tug?")["Delete"]
            ]]
            : null,
        Ui.Confirm,
        Ui.Toast
    ];
}
