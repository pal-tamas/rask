using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Data;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form of the page's own over an entry's request (<c>Ui.Form.Model(query).OnSubmit(r =&gt; Tug.Rename(id, r))</c>) in
///     two browser sessions over one real database: what somebody else saves is never written into what this reader is
///     typing, nor saved over unseen, and the reader's second press goes through.
/// </summary>
/// <remarks>
///     A field says what was typed as it is left, so while somebody types in it the server knows of no change: only a
///     browser shows what a re-read does to them then. What an entry saves and refuses is <c>RequestSavedElsewhereTests</c>'
///     and, over every database, <c>StaleFormParityTests</c>'.
/// </remarks>
[Collection(OneDatabaseCollection.Name)]
public sealed class RequestFormSavedElsewhereTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>, IAsyncLifetime
{
    private const string ToastDialog = "[data-ui-toast] [data-ui-toast-dialog]";
    private const string Refused = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-e2e-tugs-{Guid.NewGuid():N}.db");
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
    public async Task What_was_typed_and_left_stays_when_somebody_else_saves_and_the_second_press_saves_it()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<TugPage>(tug.Id);
        await using var other = await session.Page.Context.Browser!.NewContextAsync();
        var (mine, theirs) = (session.Page, await SecondAsync(session, other));

        await session.StepAsync("typed and tabbed out, then saved by somebody else: the text stays and the change is said", async () =>
        {
            await mine.Locator("#name").FillAsync("Mine");
            await mine.Keyboard.PressAsync("Tab");
            await SaveAsync(theirs, "Theirs");

            await Expect(Notice(mine)).ToBeVisibleAsync();
            await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        });

        await session.StepAsync("the first press is refused and keeps both, the second saves", () => PressTwiceAsync(mine, tug.Id));
    }

    [Fact]
    public async Task A_refused_name_is_told_as_the_field_is_left_and_the_focus_stays_where_the_reader_went()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<TugPage>(tug.Id);
        var page = session.Page;

        await session.StepAsync("a name of more than its 40 characters, tabbed out of", async () =>
        {
            await page.Locator("#name").EvaluateAsync("name => name.removeAttribute('maxlength')");
            await page.Locator("#name").FillAsync(new string('x', 41));
            await page.Keyboard.PressAsync("Tab");

            await Expect(page.Locator("#name-error")).Not.ToBeEmptyAsync();
            await Expect(page.Locator("#save")).ToBeFocusedAsync();
            Assert.Equal("Stored", (await Tug.Find(tug.Id, Token)).Name);
        });

        await session.StepAsync("the corrected name loses its message and one press saves it", async () =>
        {
            await page.Locator("#name").FillAsync("Mine");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
            await Expect(page.Locator("#name-error")).ToBeEmptyAsync();
            Assert.Equal("Mine", (await Tug.Find(tug.Id, Token)).Name);
        });
    }

    [Fact]
    public async Task Somebody_elses_save_leaves_the_caret_where_it_is_and_is_not_overwritten_by_the_first_press()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<TugPage>(tug.Id);
        await using var other = await session.Page.Context.Browser!.NewContextAsync();
        var (mine, theirs) = (session.Page, await SecondAsync(session, other));

        await session.StepAsync("somebody else saves while the cursor stands in the middle of the text", async () =>
        {
            await mine.Locator("#name").FillAsync("Mne");
            await mine.Keyboard.PressAsync("Home");
            await mine.Keyboard.PressAsync("ArrowRight");
            await SaveAsync(theirs, "Theirs");

            await Expect(Notice(mine)).ToBeVisibleAsync();
            Assert.Equal("name 1-1", await CaretAsync(mine));
            await mine.Keyboard.TypeAsync("i");
            await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        });

        await session.StepAsync("the first press is refused and keeps both, the second saves", () => PressTwiceAsync(mine, tug.Id));
    }

    [Fact]
    public async Task After_a_press_a_rule_refused_somebody_elses_save_is_told_and_the_second_press_goes_through()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<TugPage>(tug.Id);
        await using var other = await session.Page.Context.Browser!.NewContextAsync();
        var (mine, theirs) = (session.Page, await SecondAsync(session, other));

        await session.StepAsync("an empty name is refused, a name is typed and somebody else saves", async () =>
        {
            await mine.Locator("#name").FillAsync("");
            await mine.ClickAsync("#save");
            await Expect(mine.Locator("#name-error")).Not.ToBeEmptyAsync();
            await mine.Locator("#name").FillAsync("Mine");
            await SaveAsync(theirs, "Theirs");

            await Expect(Notice(mine)).ToBeVisibleAsync();
            await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        });

        await session.StepAsync("the first press is refused and keeps both, the second saves", () => PressTwiceAsync(mine, tug.Id));
    }

    [Fact]
    public async Task What_the_form_does_not_hold_and_its_own_save_draw_nothing_over_what_is_typed()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<TugPage>(tug.Id);
        var page = session.Page;

        await session.StepAsync("a job writes what the form never shows, and only the version moves", async () =>
        {
            await page.Locator("#name").FillAsync("Mine");
            await page.Keyboard.PressAsync("Home");
            await Tug.Tow(tug.Id, Token);

            await Expect(page.Locator("#version")).ToHaveTextAsync("2");
            Assert.Equal("name 0-0", await CaretAsync(page));
            await Expect(page.Locator("#name")).ToHaveValueAsync("Mine");
            await Expect(Notice(page)).ToHaveCountAsync(0);
        });

        await session.StepAsync("the press saves, and the form's own save is not said to be somebody else's", async () =>
        {
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
            await Expect(page.Locator("#version")).ToHaveTextAsync("3");
            await Expect(page.Locator("#name")).ToHaveValueAsync("Mine");
            await Expect(Notice(page)).ToHaveCountAsync(0);
            await Expect(page.Locator(ToastDialog)).ToHaveCountAsync(0);
        });
    }

    [Fact]
    public async Task A_generated_form_keeps_what_was_typed_and_the_caret_and_its_first_press_overwrites_nothing()
    {
        var tug = await Moored();
        await using var session = await OpenAsync<GeneratedTugPage>(tug.Id);
        await using var other = await session.Page.Context.Browser!.NewContextAsync();
        var (mine, theirs) = (session.Page, await SecondAsync(session, other));

        await session.StepAsync("somebody else saves while the cursor stands in the text", async () =>
        {
            await mine.Locator("#name").FillAsync("Mine");
            await mine.Keyboard.PressAsync("Home");
            await SaveAsync(theirs, "Theirs");

            await Expect(mine.Locator("#version")).ToHaveTextAsync("2");
            Assert.Equal("name 0-0", await CaretAsync(mine));
            await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        });

        await session.StepAsync("the first press is refused and keeps both, the second saves", () => PressTwiceAsync(mine, tug.Id));
    }

    // One press told and refused, the next saved, on the page whose reader typed "Mine" while "Theirs" was saved.
    private static async Task PressTwiceAsync(IPage mine, int id)
    {
        await mine.ClickAsync("#save");
        await Expect(mine.Locator(ToastDialog)).ToContainTextAsync(Refused);
        await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        Assert.Equal("Theirs", (await Tug.Find(id, Token)).Name);

        await mine.ClickAsync("#save");
        await Expect(mine.Locator("#saves")).ToHaveTextAsync("1");
        await Expect(mine.Locator("#name")).ToHaveValueAsync("Mine");
        await Expect(Notice(mine)).ToHaveCountAsync(0);
        Assert.Equal("Mine", (await Tug.Find(id, Token)).Name);
    }

    private static async Task SaveAsync(IPage page, string name)
    {
        await page.Locator("#name").FillAsync(name);
        await page.ClickAsync("#save");
        await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
    }

    private static ILocator Notice(IPage page) => page.GetByText("Someone changed this meanwhile.", new() { Exact = true });

    // The focused element's id and its selection.
    private static Task<string> CaretAsync(IPage page) => page.EvaluateAsync<string>(
        "() => { const at = document.activeElement; return `${at.id} ${at.selectionStart}-${at.selectionEnd}`; }");

    private static async Task<Tug> Moored()
    {
        var tug = Tug.Named("Stored");
        await tug.Save(cancellationToken: Token);
        return tug;
    }

    private async Task<HookSession> OpenAsync<TPage>(int id)
        where TPage : Component
    {
        var session = await HookSession.OpenAsync<TPage>(
            playwright, services: services => services.AddSingleton(new TugShown(id)), journey: nameof(RequestFormSavedElsewhereTests));
        await ReadyAsync(session.Page);
        return session;
    }

    // Somebody else, in a browser session of their own at the same page.
    private static async Task<IPage> SecondAsync(HookSession session, IBrowserContext context)
    {
        var page = await context.NewPageAsync();
        await page.GotoAsync(session.BaseUrl + "/");
        await ReadyAsync(page);
        return page;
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

/// <summary>A tug's name.</summary>
public sealed partial record TugName(string Value) : Text(Value, MaxLength: 40);

/// <summary>A tug two people rename or scrap, and a job counts the tows of.</summary>
public sealed partial class Tug : Aggregate<int>
{
    private Tug() { } // EF materialization

    /// <summary>Its name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>How often it towed, which no form shows.</summary>
    public int Tows { get; private set; }

    /// <summary>Renames it.</summary>
    /// <param name="name">The name.</param>
    public void Rename(TugName name) => Name = name.Value;

    /// <summary>Counts a tow.</summary>
    public void Tow() => Tows++;

    /// <summary>Scraps it.</summary>
    public new void Delete() => base.Delete();

    internal static Tug Named(string name) => new() { Name = name };
}

/// <summary>The tugs' database.</summary>
public sealed class TugDbContext(DbContextOptions<TugDbContext> options) : DbContext(options)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tug>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>Which tug the page shows.</summary>
/// <param name="Id">Its id.</param>
public sealed record TugShown(int Id);

/// <summary>The page: the form over the request its query reads, and the toasts.</summary>
public sealed partial class TugPage(TugShown shown) : Component
{
    private bool _ready;
    private int _saves;

    private Query<Tug.RenameRequest> Model => Query(() => Tug.RenameRequest.Of(shown.Id));

    protected override Component? HeadAssets => Markup.Title["saved elsewhere"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saves")[_saves.ToString(CultureInfo.InvariantCulture)],
        P.Id("version")[Model.Data?.Version?.Value.ToString(CultureInfo.InvariantCulture)],
        Ui.Form.Model(Model).OnSubmit(Save)[r => [
            Ui.Input.Bind(() => r.Name).Label("Name").Id("name"),
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]],
        Ui.Toast
    ];

    private async Task Save(Tug.RenameRequest request)
    {
        await Tug.Rename(shown.Id, request);
        _saves++;
    }
}

/// <summary>The same page over the generated form, beside a query that says when it has read the tug again.</summary>
public sealed partial class GeneratedTugPage(TugShown shown) : Component
{
    private bool _ready;
    private int _saves;

    private Query<Tug> Shown => Query(() => Tug.Find(shown.Id));

    protected override Component? HeadAssets => Markup.Title["saved elsewhere"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saves")[_saves.ToString(CultureInfo.InvariantCulture)],
        P.Id("version")[Shown.Data?.Version.Value.ToString(CultureInfo.InvariantCulture)],
        Form.For(Tug.Rename, shown.Id).OnSaved(Saved)[f => [
            Ui.Input.Bind(() => f.Name).Label("Name").Id("name"),
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]],
        Ui.Toast
    ];

    private Task Saved()
    {
        _saves++;
        return Task.CompletedTask;
    }
}
