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

        await session.StepAsync("the row stored with a retired fuel shows its name in the list", async () =>
        {
            await Expect(Rows(page)).ToHaveCountAsync(1);
            await Expect(Rows(page).Nth(0)).ToContainTextAsync("Leaded petrol");
        });

        await session.StepAsync("a new row's select offers the fuels in use, not the retired one", async () =>
        {
            var select = page.Locator("#new").GetByLabel("Fuel");

            await Expect(select.Locator("option", new() { HasTextString = "Diesel" })).ToHaveCountAsync(1);
            await Expect(select.Locator("option", new() { HasTextString = "AdBlue" })).ToHaveCountAsync(1);
            await Expect(select.Locator("option", new() { HasTextString = "Leaded petrol" })).ToHaveCountAsync(0);
        });

        await session.StepAsync("a new row's radio group offers the fuels in use, not the retired one", async () =>
        {
            await Expect(Radio(page, "#new", "Diesel")).ToBeCheckedAsync();
            await Expect(Radio(page, "#new", "AdBlue")).Not.ToBeCheckedAsync();
            await Expect(Radio(page, "#new", "Leaded petrol")).ToHaveCountAsync(0);
        });

        await session.StepAsync("a fuel picked in the select and another in the radio group are saved and listed by name", async () =>
        {
            await page.Locator("#new").GetByLabel("Fuel").SelectOptionAsync(new SelectOptionValue { Label = "AdBlue" });
            await Radio(page, "#new", "AdBlue").ClickAsync();
            await Expect(Radio(page, "#new", "AdBlue")).ToBeCheckedAsync();
            await page.ClickAsync("#save-new");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("new: AB|AB");
            await Expect(Rows(page)).ToHaveCountAsync(2);
            await Expect(Rows(page).Nth(1)).ToContainTextAsync("AdBlue");
        });

        await session.StepAsync("the row holding the retired fuel shows it selected in its select and checked in its radio group", async () =>
        {
            var select = page.Locator("#existing").GetByLabel("Fuel");

            await Expect(select.Locator("option:checked")).ToHaveTextAsync("Leaded petrol");
            await Expect(select.Locator("option", new() { HasTextString = "Diesel" })).ToHaveCountAsync(1);
            await Expect(Radio(page, "#existing", "Leaded petrol")).ToBeCheckedAsync();
            await Expect(Radio(page, "#existing", "Diesel")).Not.ToBeCheckedAsync();
        });

        await session.StepAsync("the row saved as it is keeps its retired fuel", async () =>
        {
            await page.ClickAsync("#save-existing");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("existing: L|L");
            await Expect(Rows(page).Nth(0)).ToContainTextAsync("Leaded petrol");
        });

        await session.StepAsync("the row moved off the retired fuel through its radio group is saved with the new one", async () =>
        {
            await Radio(page, "#existing", "Diesel").ClickAsync();
            await Expect(Radio(page, "#existing", "Diesel")).ToBeCheckedAsync();
            await page.ClickAsync("#save-existing");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("existing: L|D");
        });
    }
}

/// <summary>A fuel kept in code, one of them no longer sold.</summary>
public sealed partial record JourneyFuel : Code
{
    [Display(Name = "Diesel")]
    public static readonly JourneyFuel Diesel = new(1, "D");

    [Display(Name = "AdBlue")]
    public static readonly JourneyFuel AdBlue = new(2, "AB");

    [Retired]
    [Display(Name = "Leaded petrol")]
    public static readonly JourneyFuel Leaded = new(3, "L");
}

/// <summary>A list of tank fills, a form for a new one and a form for the first, stored with a retired fuel.</summary>
public sealed partial class CodeChoicesPage : Component
{
    private readonly Fill _new = new();
    private readonly Fill _existing = new() { Fuel = JourneyFuel.Leaded, Spare = JourneyFuel.Leaded };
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
                    Ui.TableColumns[Ui.TableColumn["Fuel"], Ui.TableColumn["Spare"]],
                    Ui.TableRows[_rows.Select((row, i) => Ui.TableRow.Key(i)[Ui.TableCell.For(() => row.Fuel), Ui.TableCell.For(() => row.Spare)])]
                ]
            ],
            Div.Id("new")[FormOf(_new, "save-new", SaveNew)],
            Div.Id("existing")[FormOf(_existing, "save-existing", SaveExisting)],
            P.Id("saved")[_saved]
        ];

    private static Component FormOf(Fill fill, string save, Func<Fill, Task> saved) =>
        Form.Model(fill).OnSubmit(saved)[
            Ui.Select.Bind(() => fill.Fuel).Label("Fuel"),
            Ui.RadioGroup.Bind(() => fill.Spare).Label("Spare"),
            Ui.Button.Primary.Submit.Id(save)["Save"]
        ];

    private Task SaveNew(Fill fill)
    {
        _rows.Add(fill.Copy());
        _saved = $"new: {fill.Fuel.Code}|{fill.Spare.Code}";
        return Task.CompletedTask;
    }

    private Task SaveExisting(Fill fill)
    {
        _rows[0] = fill.Copy();
        _saved = $"existing: {fill.Fuel.Code}|{fill.Spare.Code}";
        return Task.CompletedTask;
    }

    /// <summary>A fill of a tank: the fuel it took and the spare one it may take.</summary>
    public sealed class Fill
    {
        public JourneyFuel Fuel { get; set; } = JourneyFuel.Diesel;

        public JourneyFuel Spare { get; set; } = JourneyFuel.Diesel;

        public Fill Copy() => new() { Fuel = Fuel, Spare = Spare };
    }
}
