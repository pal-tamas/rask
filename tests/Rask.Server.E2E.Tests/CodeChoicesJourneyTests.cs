using System.ComponentModel.DataAnnotations;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A select and a radio group bound to a code, with no options written, in a real browser: a value picked is saved,
///     a retired one is not offered for a new row, and a row that holds one still shows it — in its cell, its select and
///     its radio group — and keeps it when saved.
/// </summary>
public sealed class CodeChoicesJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static ILocator Rows(IPage page) => page.Locator("#rows tbody tr");

    private static ILocator Radio(IPage page, string form, string name) =>
        page.Locator(form).GetByRole(Microsoft.Playwright.AriaRole.Radio, new() { Name = name, Exact = true });

    [Fact]
    public async Task A_code_is_picked_and_saved_through_a_select_and_a_radio_group_and_a_retired_one_stays_on_its_row()
    {
        await using var session = await HookSession.OpenAsync<CodeChoicesPage>(
            playwright, environment: "Development", journey: nameof(CodeChoicesJourneyTests));
        var page = session.Page;
        await Expect(page.Locator("#ready")).ToHaveTextAsync("ready");

        await session.StepAsync("the row stored with a retired package shows its name in the list", async () =>
        {
            await Expect(Rows(page)).ToHaveCountAsync(1);
            await Expect(Rows(page).Nth(0)).ToContainTextAsync("Old crate");
        });

        await session.StepAsync("a new row's select offers the packages in use, not the retired one", async () =>
        {
            var select = page.Locator("#new").GetByLabel("Package");

            await Expect(select.Locator("option", new() { HasTextString = "Box" })).ToHaveCountAsync(1);
            await Expect(select.Locator("option", new() { HasTextString = "Bag" })).ToHaveCountAsync(1);
            await Expect(select.Locator("option", new() { HasTextString = "Old crate" })).ToHaveCountAsync(0);
        });

        await session.StepAsync("a new row's radio group offers the packages in use, not the retired one", async () =>
        {
            await Expect(Radio(page, "#new", "Box")).ToBeCheckedAsync();
            await Expect(Radio(page, "#new", "Bag")).Not.ToBeCheckedAsync();
            await Expect(Radio(page, "#new", "Old crate")).ToHaveCountAsync(0);
        });

        await session.StepAsync("a package picked in the select and another in the radio group are saved and listed by name", async () =>
        {
            await page.Locator("#new").GetByLabel("Package").SelectOptionAsync(new SelectOptionValue { Label = "Bag" });
            await Radio(page, "#new", "Bag").ClickAsync();
            await Expect(Radio(page, "#new", "Bag")).ToBeCheckedAsync();
            await page.ClickAsync("#save-new");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("new: AB|AB");
            await Expect(Rows(page)).ToHaveCountAsync(2);
            await Expect(Rows(page).Nth(1)).ToContainTextAsync("Bag");
        });

        await session.StepAsync("the row holding the retired package shows it selected in its select and checked in its radio group", async () =>
        {
            var select = page.Locator("#existing").GetByLabel("Package");

            await Expect(select.Locator("option:checked")).ToHaveTextAsync("Old crate");
            await Expect(select.Locator("option", new() { HasTextString = "Box" })).ToHaveCountAsync(1);
            await Expect(Radio(page, "#existing", "Old crate")).ToBeCheckedAsync();
            await Expect(Radio(page, "#existing", "Box")).Not.ToBeCheckedAsync();
        });

        await session.StepAsync("the row saved as it is keeps its retired package", async () =>
        {
            await page.ClickAsync("#save-existing");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("existing: L|L");
            await Expect(Rows(page).Nth(0)).ToContainTextAsync("Old crate");
        });

        await session.StepAsync("the row moved off the retired package through its radio group is saved with the new one", async () =>
        {
            await Radio(page, "#existing", "Box").ClickAsync();
            await Expect(Radio(page, "#existing", "Box")).ToBeCheckedAsync();
            await page.ClickAsync("#save-existing");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("existing: L|D");
        });
    }
}

/// <summary>A package kept in code, one of them no longer sold.</summary>
public sealed partial record JourneyPackage : Code
{
    [Display(Name = "Box")]
    public static readonly JourneyPackage Box = new(1, "D");

    [Display(Name = "Bag")]
    public static readonly JourneyPackage Bag = new(2, "AB");

    [Retired]
    [Display(Name = "Old crate")]
    public static readonly JourneyPackage Crate = new(3, "L");
}

/// <summary>A list of yard fills, a form for a new one and a form for the first, stored with a retired package.</summary>
public sealed partial class CodeChoicesPage : Component
{
    private readonly Fill _new = new();
    private readonly Fill _existing = new() { Package = JourneyPackage.Crate, Spare = JourneyPackage.Crate };
    private readonly List<Fill> _rows;
    private string _saved = "";

    public CodeChoicesPage() => _rows = [_existing.Copy()];

    protected override Component? HeadAssets => Markup.Title["code-choices"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Main[
            P.Id("ready")["ready"],
            Div.Id("rows")[
                Ui.Table[
                    Ui.TableHeader[Ui.TableRow[Ui.TableHead["Package"], Ui.TableHead["Spare"]]],
                    Ui.TableBody[_rows.Select((row, i) => Ui.TableRow.Key(i)[Ui.TableCell[row.Package.Name], Ui.TableCell[row.Spare.Name]])]
                ]
            ],
            Div.Id("new")[FormOf(_new, "save-new", SaveNew)],
            Div.Id("existing")[FormOf(_existing, "save-existing", SaveExisting)],
            P.Id("saved")[_saved]
        ];

    private static Component FormOf(Fill fill, string save, Func<Fill, Task> saved) =>
        Form.Model(fill).OnSubmit(saved)[
            Ui.Field[Ui.FieldLabel["Package"], Ui.NativeSelect.Bind(() => fill.Package)],
            Ui.Field[Ui.FieldLabel["Spare"], Ui.RadioGroup.Bind(() => fill.Spare)],
            Ui.Button.Submit.Id(save)["Save"]
        ];

    private Task SaveNew(Fill fill)
    {
        _rows.Add(fill.Copy());
        _saved = $"new: {fill.Package.Code}|{fill.Spare.Code}";
        return Task.CompletedTask;
    }

    private Task SaveExisting(Fill fill)
    {
        _rows[0] = fill.Copy();
        _saved = $"existing: {fill.Package.Code}|{fill.Spare.Code}";
        return Task.CompletedTask;
    }

    /// <summary>A fill of a yard: the package it took and the spare one it may take.</summary>
    public sealed class Fill
    {
        public JourneyPackage Package { get; set; } = JourneyPackage.Box;

        public JourneyPackage Spare { get; set; } = JourneyPackage.Box;

        public Fill Copy() => new() { Package = Package, Spare = Spare };
    }
}
