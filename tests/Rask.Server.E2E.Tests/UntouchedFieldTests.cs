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
///     A new record's form over its entry's request in a real browser, filled with the keyboard: a field the reader has not
///     been to says nothing as the one before it is left, one tabbed through empty says nothing either, and Save says them
///     all and puts the reader in the first.
/// </summary>
/// <remarks>What each kind of rule does is <c>UntouchedFieldTests</c>' in Rask.Core.Tests; what leaves the page as a field is left is a browser's.</remarks>
[Collection(OneDatabaseCollection.Name)]
public sealed class UntouchedFieldTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>, IAsyncLifetime
{
    private const string Invalid = "[aria-invalid=true]";

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"rask-e2e-floats-{Guid.NewGuid():N}.db");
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
    public async Task A_new_records_form_says_nothing_of_the_fields_nobody_has_been_to_until_it_is_saved()
    {
        await using var session = await HookSession.OpenAsync<PontoonPage>(playwright, beforeLoad: SentFrames.Keep, journey: nameof(UntouchedFieldTests));
        var page = session.Page;
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");

        await session.StepAsync("the first field typed and tabbed out of marks no other", async () =>
        {
            await page.Locator("#name").FillAsync("North");
            await page.Keyboard.PressAsync("Tab");

            await Expect(page.Locator("#heard")).ToHaveTextAsync("North");
            await Expect(page.Locator(Invalid)).ToHaveCountAsync(0);
        });

        await session.StepAsync("a field tabbed through with nothing typed says nothing, and nothing is sent for it", async () =>
        {
            await Expect(page.Locator("#quay")).ToBeFocusedAsync();
            var before = await page.EvaluateAsync<int>("() => window.__kept.length");
            await page.Keyboard.PressAsync("Tab");
            await Expect(page.Locator("#length")).ToBeFocusedAsync();
            await page.Locator("#length").FillAsync("30");
            await page.Keyboard.PressAsync("Tab");

            await Expect(page.Locator("#long")).ToHaveTextAsync("30");
            await Expect(page.Locator(Invalid)).ToHaveCountAsync(0);
            Assert.Equal(before + 1, await page.EvaluateAsync<int>("() => window.__kept.length"));
        });

        await session.StepAsync("a field typed into and cleared again is required", async () =>
        {
            await page.Locator("#quay").FillAsync("A");
            await page.Keyboard.PressAsync("Tab");
            await page.Locator("#quay").FillAsync("");
            await page.Keyboard.PressAsync("Tab");

            await Expect(page.Locator("#quay")).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(page.Locator(Invalid)).ToHaveCountAsync(1);
        });

        await session.StepAsync("Save says every field and the focus goes to the first refused", async () =>
        {
            await page.ClickAsync("#save");

            await Expect(page.Locator(Invalid)).ToHaveCountAsync(2);
            await Expect(page.Locator("#quay")).ToBeFocusedAsync();
            await Expect(page.Locator("#depth")).ToHaveAttributeAsync("aria-invalid", "true");
        });

        await session.StepAsync("filled in, it is saved", async () =>
        {
            await page.Locator("#quay").FillAsync("A");
            await page.Locator("#depth").FillAsync("6");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
            await Expect(page.Locator(Invalid)).ToHaveCountAsync(0);
            Assert.Empty(session.PageErrors);
        });
    }

    // The browser refuses a submit over a number under its `min`, in its own words and before the page hears of it: the empty
    // fields stayed unmarked until the reader had put that one right.
    [Fact]
    public async Task A_number_under_its_least_is_refused_in_the_pages_words_and_every_other_field_with_it()
    {
        await using var session = await HookSession.OpenAsync<PontoonPage>(playwright, journey: nameof(UntouchedFieldTests) + "-least");
        var page = session.Page;
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");

        await session.StepAsync("Save pressed over a length of nought says that and both empty fields", async () =>
        {
            await page.Locator("#name").FillAsync("North");
            await page.Locator("#length").FillAsync("0");
            await page.ClickAsync("#save");

            await Expect(page.Locator(Invalid)).ToHaveCountAsync(3);
            await Expect(page.Locator("#length")).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(page.Locator("[data-slot=field-error]").Filter(new() { HasText = "Enter 1 or more." })).ToHaveCountAsync(1);
            await Expect(page.Locator("#quay")).ToBeFocusedAsync();
        });

        await session.StepAsync("the field still keeps to its least under the arrow keys", async () =>
        {
            await page.Locator("#length").FillAsync("2");
            await page.Locator("#length").PressAsync("ArrowDown");
            await page.Locator("#length").PressAsync("ArrowDown");

            await Expect(page.Locator("#length")).ToHaveValueAsync("1");
        });

        await session.StepAsync("put right, it is saved", async () =>
        {
            await page.Locator("#quay").FillAsync("A");
            await page.Locator("#depth").FillAsync("6");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saves")).ToHaveTextAsync("1");
            Assert.Empty(session.PageErrors);
        });
    }

    private PontoonDbContext Open() =>
        new(new DbContextOptionsBuilder<PontoonDbContext>().UseSqlite($"Data Source={_file}")
            .AddInterceptors(_data.GetServices<ISaveChangesInterceptor>()).Options);
}

/// <summary>A pontoon's name.</summary>
public sealed partial record PontoonName(string Value) : Text(Value, MaxLength: 40);

/// <summary>A measure of a pontoon, in metres.</summary>
public sealed partial record PontoonMetres(decimal Value) : Number(Value, Min: 1);

/// <summary>A pontoon: everything about it must be given.</summary>
public sealed partial class Pontoon : Aggregate<int>
{
    private Pontoon() { } // EF materialization

    /// <summary>Its name.</summary>
    public PontoonName Name { get; private set; }

    /// <summary>The quay it lies at.</summary>
    public PontoonName Quay { get; private set; }

    /// <summary>Its length.</summary>
    public PontoonMetres Length { get; private set; }

    /// <summary>Its depth.</summary>
    public PontoonMetres Depth { get; private set; }

    /// <summary>A new pontoon.</summary>
    /// <param name="r">What it is made of.</param>
    /// <returns>The saved pontoon.</returns>
    public static Task<Pontoon> Create(CreateRequest r) => Create<Pontoon>(r);
}

/// <summary>The pontoons' database.</summary>
public sealed class PontoonDbContext(DbContextOptions<PontoonDbContext> options) : RaskDbContext(options);

/// <summary>The page: a new pontoon's form.</summary>
public sealed partial class PontoonPage : Component
{
    private readonly Pontoon.CreateRequest Model = new();
    private bool _ready;
    private int _saves;

    protected override Component? HeadAssets => Markup.Title["new pontoon"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saves")[_saves.ToString(CultureInfo.InvariantCulture)],
        P.Id("heard")[Model.Name],
        P.Id("long")[string.Create(CultureInfo.InvariantCulture, $"{Model.Length}")],
        Form.Model(Model).OnSubmit(Save)[r => [
            Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => r.Name).Id("name")],
            Ui.Field[Ui.FieldLabel["Quay"], Ui.Input.Bind(() => r.Quay).Id("quay")],
            // The browser's own number field, whose `min` is what the page answers for.
            Ui.Field[Ui.FieldLabel["Length"], Input.Bind(() => r.Length).Id("length")],
            Ui.Field[Ui.FieldLabel["Depth"], Ui.Input.Bind(() => r.Depth).Id("depth")],
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]]
    ];

    private async Task Save(Pontoon.CreateRequest request)
    {
        await Pontoon.Create(request);
        _saves++;
    }
}
