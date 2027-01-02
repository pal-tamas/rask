using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     An app's supply editor (nightly .3033): two pickers over the same seven rows the editor reads in its
///     <c>OnMount</c>, keyed after <c>.Choices(rows)</c> as an app's <c>Picker</c> keys them — one <c>.Live()</c> with an
///     <c>AfterBind</c>, one not. Each opens on all seven, picks one, and opens on all seven again; the live one opened
///     on "Nincs találat" with no row at all, because the rows read after the first render landed on the instance the
///     key set aside.
/// </summary>
/// <remarks>
///     A journey for each reader's language, over a host of its own: at a desktop's width, then at a phone's on the
///     editor opened again, the live picker's walk and then the waiting one's.
/// </remarks>
public sealed class ChoicesReadAfterMountTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string EditorPath = "/choices-after-mount";

    private static ILocator Options(IPage page, string box) => page.Locator($"#{box} [role=option]:visible");

    private static async Task OpenAsync(IPage page, string box)
    {
        await page.ClickAsync($"#{box} [data-ui-select-button]");
        await Expect(page.Locator($"#{box} [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "true");
    }

    private static async Task ListsEveryRowAsync(IPage page, string box)
    {
        await OpenAsync(page, box);
        await Expect(Options(page, box)).ToHaveCountAsync(ChoicesEditor.Rows.Length);
        await Expect(page.Locator($"#{box} [data-ui-listbox-empty]")).ToBeHiddenAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(page.Locator($"#{box} [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
    }

    // The editor opened from the list, its rows read.
    private static async Task NewSupplyAsync(IPage page)
    {
        await page.ClickAsync("#new");
        await Expect(page.Locator("#read")).ToHaveTextAsync("7");
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("hu-HU")]
    public async Task Both_pickers_list_every_row_pick_one_and_list_every_row_again_at_a_desktops_and_a_phones_width(string locale)
    {
        await using var session = await HookSession.OpenAsync<ChoicesEditorApp>(
            playwright, new() { Locale = locale, ViewportSize = new() { Width = 1280, Height = 800 } },
            path: EditorPath, cultures: o => o.SupportedCultures.Add(Culture.Hu), journey: nameof(ChoicesReadAfterMountTests) + "-" + locale);
        var page = session.Page;

        foreach (var width in new[] { 1280, 390 })
        {
            await session.StepAsync($"at {width} px a live picker lists every row, picks one, runs its AfterBind and lists every row again", async () =>
            {
                if (width != 1280)
                {
                    await page.SetViewportSizeAsync(width, 800);
                    await page.GotoAsync(session.BaseUrl + EditorPath);
                }

                await NewSupplyAsync(page);

                await ListsEveryRowAsync(page, "live");
                await OpenAsync(page, "live");
                await Options(page, "live").Filter(new() { HasText = "Gamma Bt." }).ClickAsync();

                await Expect(page.Locator("#company")).ToHaveTextAsync("3");
                await Expect(page.Locator("#after")).ToHaveTextAsync("1");
                await Expect(page.Locator("#live [data-ui-select-button]")).ToContainTextAsync("Gamma Bt.");
                await ListsEveryRowAsync(page, "live");
                Assert.Empty(session.PageErrors);
            });
            await session.StepAsync($"at {width} px a picker that waits for the next action lists every row and hands over its pick", async () =>
            {
                await ListsEveryRowAsync(page, "held");
                await OpenAsync(page, "held");
                await Options(page, "held").Filter(new() { HasText = "Éta Kft." }).ClickAsync();
                await page.ClickAsync("#check");

                await Expect(page.Locator("#supplier")).ToHaveTextAsync("7");
                await Expect(page.Locator("#held [data-ui-select-button]")).ToContainTextAsync("Éta Kft.");
                await ListsEveryRowAsync(page, "held");
                Assert.Empty(session.PageErrors);
            });
        }
    }
}

/// <summary>The app: its router.</summary>
public sealed partial class ChoicesEditorApp : Component
{
    protected override Component? HeadAssets => [Markup.Title["choices"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override Component? Render() => Router;
}

/// <summary>The list the editor opens from, as an app's supplies page opens its editor.</summary>
[Route("/choices-after-mount")]
public sealed partial class ChoicesAfterMountPage : Component
{
    private bool _editing;

    protected override Component? Render() => Main[
        Ui.Button.Id("new").OnClick(() => _editing = true)["New supply"],
        _editing ? ChoicesEditor : null
    ];
}

/// <summary>An app's <c>SupplyEditor</c>: the rows read in <c>OnMount</c>, after an await, and a picker over them each.</summary>
public sealed partial class ChoicesEditor : Component
{
    internal static readonly Ui.Choice<int>[] Rows =
    [
        new(1, "Alfa Kft."), new(2, "Béta Zrt."), new(3, "Gamma Bt."), new(4, "Delta Kft."),
        new(5, "Epszilon Zrt."), new(6, "Zéta Bt."), new(7, "Éta Kft."),
    ];

    private readonly Supply _form = new();
    private Ui.Choice<int>[] _companies = [];
    private int _afterBinds;

    protected override async Task OnMount()
    {
        await Task.Delay(150);
        _companies = Rows;
    }

    protected override Component? Render() =>
    [
        Form.Model(_form)[
            Div.Id("live")[
                Ui.Field[
                    Ui.Label["Company"],
                    Ui.Select.Bind(() => _form.CompanyId).Choices(_companies)
                        .Key("company").Live().AfterBind(_ => _afterBinds++).Listbox.Searchable(true)
                ]
            ],
            Div.Id("held")[
                Ui.Field[
                    Ui.Label["Supplier"],
                    Ui.Select.Bind(() => _form.SupplierId).Choices(_companies).Key("supplier").Listbox.Searchable(true)
                ]
            ]
        ],
        Ui.Button.Id("check").OnClick(() => { })["Check"],
        P.Id("read")[_companies.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)],
        P.Id("company")[_form.CompanyId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"],
        P.Id("supplier")[_form.SupplierId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"],
        P.Id("after")[_afterBinds.ToString(System.Globalization.CultureInfo.InvariantCulture)]
    ];

    /// <summary>The supply the editor writes.</summary>
    public sealed class Supply
    {
        public int? CompanyId { get; set; }

        public int? SupplierId { get; set; }
    }
}
