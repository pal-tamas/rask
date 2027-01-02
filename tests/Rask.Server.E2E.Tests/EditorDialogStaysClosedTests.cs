using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The kit's list as a list page writes it — <c>Ui.Table</c> sorted in the address, each row's ⋯ menu with an edit
///     link and a <c>MenuItem.Confirm</c>, a <c>Ui.Dialog</c> editor over it at <c>?edit=</c>, <c>Ui.Confirm</c> beside it — on a
///     desk and on a phone. A dialog the reader closed stays closed: through a while left alone, through a press the
///     host answers, through the tab hidden and shown again; and closing the editor takes out of the address only its
///     own key. One journey over one host: at each width, a step per way of closing and one for the sorted address,
///     each from a fresh load of the list.
/// </summary>
/// <remarks>
///     Found in two apps as an editor or a question that came back open after it was closed: each app wrote its own
///     browser test for it, and these are those tests on the kit itself.
/// </remarks>
public sealed class EditorDialogStaysClosedTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Editor = "dialog[data-rask-modal-open]";

    private const string Question = "#ui-confirm";

    private const string Hidden =
        """
        () => {
            Object.defineProperty(document, "visibilityState", {configurable: true, get: () => "hidden"});
            Object.defineProperty(document, "hidden", {configurable: true, get: () => true});
            document.dispatchEvent(new Event("visibilitychange"));
        }
        """;

    private const string Visible =
        """
        () => {
            Object.defineProperty(document, "visibilityState", {configurable: true, get: () => "visible"});
            Object.defineProperty(document, "hidden", {configurable: true, get: () => false});
            document.dispatchEvent(new Event("visibilitychange"));
        }
        """;

    [Fact]
    public async Task A_dialog_the_reader_closed_stays_closed_and_closing_the_editor_takes_out_only_its_own_key_on_a_desk_and_a_phone()
    {
        await using var session = await HookSession.OpenAsync<SupplierListApp>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } }, path: "/suppliers",
            services: KitQuestions.Drawn, journey: nameof(EditorDialogStaysClosedTests));
        var page = session.Page;

        foreach (var width in new[] { 1280, 390 })
        {
            foreach (var way in new[] { "editor by the backdrop", "question by Escape", "question by No" })
            {
                await session.StepAsync($"at {width} px, the {way}: it stays closed through a wait, a sort and the tab coming back", async () =>
                {
                    await LoadAsync(session, width, "/suppliers");
                    await CloseAsync(page, way);

                    await page.WaitForTimeoutAsync(2000);
                    var openAfterAWait = await OpenDialogsAsync(page);
                    await page.Locator("th button", new() { HasText = "City" }).ClickAsync();
                    await Expect(page.Locator("#suppliers tbody tr td:first-child")).ToHaveTextAsync(["Bothman & Sons", "Aminoff Freight", "Geidt Logistics", "Levin Oil"]);
                    await page.WaitForTimeoutAsync(500);
                    var openAfterASort = await OpenDialogsAsync(page);
                    await page.EvaluateAsync(Hidden);
                    await page.WaitForTimeoutAsync(300);
                    await page.EvaluateAsync(Visible);
                    await page.WaitForTimeoutAsync(1000);
                    var openAfterTheTabCameBack = await OpenDialogsAsync(page);

                    Assert.Equal(0, openAfterAWait);
                    Assert.Equal(0, openAfterASort);
                    Assert.Equal(0, openAfterTheTabCameBack);
                    Assert.DoesNotContain("edit=", page.Url, StringComparison.Ordinal);
                    await Expect(page.Locator("#archived")).ToHaveTextAsync("archived=0");
                });
            }

            await session.StepAsync($"at {width} px, Escape on an editor opened at a sorted address takes out the edit key and keeps the sort", async () =>
            {
                await LoadAsync(session, width, "/suppliers?sort=city&dir=descending&edit=2");
                await Expect(page.Locator(Editor)).ToBeVisibleAsync();
                await Expect(page.Locator("#name")).ToHaveValueAsync("Bothman & Sons");

                await page.FocusAsync("#name");
                await page.Keyboard.PressAsync("Escape");

                await Expect(page.Locator(Editor)).ToBeHiddenAsync();
                await Expect(page).ToHaveURLAsync(session.BaseUrl + "/suppliers?sort=city&dir=descending");
                await Expect(page.Locator("#suppliers tbody tr td:first-child")).ToHaveTextAsync(["Levin Oil", "Geidt Logistics", "Aminoff Freight", "Bothman & Sons"]);
            });
        }
    }

    // A fresh load at the width, as the reader comes to the list: what a step leaves behind (a sort, the tab's
    // visibility, an archive asked about) is not the next one's.
    private static async Task LoadAsync(HookSession session, int width, string path)
    {
        await session.Page.SetViewportSizeAsync(width, 800);
        await session.Page.GotoAsync(session.BaseUrl + path);
        await session.HooksLoadedAsync();
        await Expect(session.Page.Locator("#suppliers tbody tr")).ToHaveCountAsync(4);
    }

    private static async Task CloseAsync(IPage page, string way)
    {
        var row = page.Locator("#suppliers tbody tr", new() { HasText = "Geidt Logistics" });
        await row.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Actions" }).ClickAsync();
        if (way == "editor by the backdrop")
        {
            await row.GetByRole(Microsoft.Playwright.AriaRole.Menuitem, new() { Name = "Edit" }).ClickAsync();
            await Expect(page.Locator(Editor)).ToBeVisibleAsync();
            await Expect(page.Locator("#name")).ToHaveValueAsync("Geidt Logistics");
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("edit=3"));
            await PressOutsideAsync(page);
            await Expect(page.Locator(Editor)).ToBeHiddenAsync();
            return;
        }

        await row.GetByRole(Microsoft.Playwright.AriaRole.Menuitem, new() { Name = "Archive" }).ClickAsync();
        await Expect(page.Locator(Question)).ToBeVisibleAsync();
        if (way == "question by Escape")
        {
            await page.Keyboard.PressAsync("Escape");
        }
        else
        {
            await page.ClickAsync(Question + " [data-rask-confirm-dialog=no]");
        }

        await Expect(page.Locator(Question)).ToBeHiddenAsync();
    }

    // The backdrop: halfway between the editor's panel and the viewport's bottom edge, or its top one if it is nearer.
    private static async Task PressOutsideAsync(IPage page)
    {
        var at = await page.Locator(Editor).EvaluateAsync<double[]>(
            """
            d => {
                const panel = [...d.querySelectorAll('*')].map(e => e.getBoundingClientRect()).filter(r => r.width > 0)
                    .reduce((a, r) => ({ top: Math.min(a.top, r.top), bottom: Math.max(a.bottom, r.bottom) }), { top: innerHeight, bottom: 0 });
                const below = innerHeight - panel.bottom, above = panel.top;
                return [innerWidth / 2, below >= above ? panel.bottom + below / 2 : above / 2];
            }
            """);
        await page.Mouse.ClickAsync((float)at[0], (float)at[1]);
    }

    private static Task<int> OpenDialogsAsync(IPage page) => page.EvaluateAsync<int>("() => document.querySelectorAll('dialog[open]').length");
}

/// <summary>The app as a list page's layout is: a router, and the kit's question beside it.</summary>
public sealed partial class SupplierListApp : Component
{
    protected override Component? HeadAssets => Markup.Title["supplier list"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Router
    ];
}

/// <summary>
///     The suppliers, sorted in the address (<c>?sort=</c>, <c>?dir=</c>), each row's ⋯ holding Edit — opening the editor
///     over the list at <c>?edit=</c> — and an Archive that asks first.
/// </summary>
[Route("/suppliers")]
public sealed partial class SupplierListPage(RouteState route) : Component
{
    private static readonly SupplierListRow[] Suppliers =
    [
        new(1, "Aminoff Freight", "Oslo"), new(2, "Bothman & Sons", "Leeds"), new(3, "Geidt Logistics", "Porto"), new(4, "Levin Oil", "Tartu"),
    ];

    private SupplierListRow _draft = new(0, "", "");
    private string? _drafted;
    private int _archived;

    [QueryParam] public SupplierListSort Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam] public string? Edit { get; set; }

    protected override Component? Render() =>
        Main.Class("space-y-4 p-4")[
            P.Id("archived")["archived=" + _archived.ToString(CultureInfo.InvariantCulture)],
            Ui.Table.Id("suppliers")[
                Ui.TableHeader[Ui.TableRow[Heading(SupplierListSort.Name, "Supplier"), Heading(SupplierListSort.City, "City"), Ui.TableHead["Menu"]]],
                Ui.TableBody[
                    Sorted().Select(supplier => Ui.TableRow.Key(supplier.Id)[
                        Ui.TableCell[supplier.Name],
                        Ui.TableCell[supplier.City],
                        Ui.TableCell[Ui.DropdownMenu[
                            Ui.DropdownMenuTrigger[Ui.Button.Aria("label", "Actions")["…"]],
                            Ui.DropdownMenuContent[
                                Ui.DropdownMenuItem.Href(route.With("edit", supplier.Id.ToString(CultureInfo.InvariantCulture)))["Edit"],
                                Ui.DropdownMenuItem.OnClick(() => _archived++).Confirm($"Archive {supplier.Name}?")["Archive"]]]]
                    ])
                ]
            ],
            Ui.Dialog.Id("editor").Open(Edit is not null).OnClose(() => Go.Without("edit").Replacing())[
                Ui.DialogTitle["Edit supplier"],
                Edit is null
                    ? null
                    : Form.Model(Drafted()).OnSubmit(_ => Go.Without("edit").Replacing())[
                        Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _draft.Name).Id("name")],
                        Ui.Button.Submit["Save"],
                        Ui.Button.Outline.Href(route.With("edit", null))["Cancel"]
                    ]
            ]
        ];

    private Component Heading(SupplierListSort by, string words) =>
        Ui.TableHead[Ui.Button.Ghost.OnClick(() => Go.With("sort", by.ToString().ToLowerInvariant()))[words]];

    private IEnumerable<SupplierListRow> Sorted()
    {
        Func<SupplierListRow, string> by = Sort == SupplierListSort.City ? static s => s.City : static s => s.Name;
        return Dir == SortDirection.Descending
            ? Suppliers.OrderByDescending(by, StringComparer.Ordinal)
            : Suppliers.OrderBy(by, StringComparer.Ordinal);
    }

    // The record the address names, copied for the form once per opening.
    private SupplierListRow Drafted()
    {
        if (!string.Equals(_drafted, Edit, StringComparison.Ordinal))
        {
            _drafted = Edit;
            _draft = Array.Find(Suppliers, s => string.Equals(s.Id.ToString(CultureInfo.InvariantCulture), Edit, StringComparison.Ordinal)) is { } found
                ? found with { }
                : new SupplierListRow(0, "", "");
        }

        return _draft;
    }
}

/// <summary>A supplier as the list shows it.</summary>
public sealed record SupplierListRow(int Id, string Name, string City)
{
    public string Name { get; set; } = Name;
}

/// <summary>The suppliers list's sortable columns.</summary>
public enum SupplierListSort
{
    Name,
    City,
}
