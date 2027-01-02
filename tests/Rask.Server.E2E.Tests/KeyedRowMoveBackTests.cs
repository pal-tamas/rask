using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A report form in a real browser: its columns added, two grouped
///     to the front, one moved up, then a row moved down and up again, and one removed. The move back was lost.
/// </summary>
public sealed class KeyedRowMoveBackTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_row_moved_down_and_then_up_again_lands_where_the_last_move_put_it()
    {
        await using var session = await HookSession.OpenAsync<ReportColumnsPage>(playwright, journey: nameof(KeyedRowMoveBackTests));
        var page = session.Page;

        await session.StepAsync("the columns are added and two are grouped to the front", async () =>
        {
            await page.ClickAsync("#add");
            await Expect(Names(page)).ToHaveCountAsync(6);
            await Tick(page, "Quantity", 2);
            await Tick(page, "Net", 2);
            await Tick(page, "Vehicle", 1);
            await Tick(page, "Product", 1);

            await Expect(Names(page)).ToHaveTextAsync(["Vehicle", "Product", "Km", "Date", "Quantity", "Net"]);
        });

        await session.StepAsync("a row moved up, another down and up again, and one removed land where the last move put them", async () =>
        {
            await page.Locator("button[aria-label='Up: Date']").ClickAsync();
            await Expect(Names(page)).ToHaveTextAsync(["Vehicle", "Product", "Date", "Km", "Quantity", "Net"]);
            await page.Locator("button[aria-label='Down: Quantity']").ClickAsync();
            await Expect(Names(page)).ToHaveTextAsync(["Vehicle", "Product", "Date", "Km", "Net", "Quantity"]);
            await page.Locator("button[aria-label='Up: Quantity']").ClickAsync();
            await Expect(Names(page)).ToHaveTextAsync(["Vehicle", "Product", "Date", "Km", "Quantity", "Net"]);
            await page.Locator("button[aria-label='Remove: Km']").ClickAsync();

            await Expect(Names(page)).ToHaveTextAsync(["Vehicle", "Product", "Date", "Quantity", "Net"]);
            Assert.Empty(session.PageErrors);
        });
    }

    private static ILocator Names(IPage page) => page.Locator("table tbody tr td:first-child");

    private static async Task Tick(IPage page, string name, int cell)
    {
        var box = page.Locator("table tbody tr", new() { Has = page.Locator("td:first-child", new() { HasTextString = name }) })
            .Locator("td").Nth(cell).Locator("input[type=checkbox]");
        await box.ClickAsync();
        await Expect(box).ToBeCheckedAsync();
    }
}

/// <summary>A report's columns in a table: the grouped ones first, each row keyed by its column and moved among those of its kind by buttons that are disabled at its ends.</summary>
public sealed partial class ReportColumnsPage : Component
{
    private static readonly string[] Catalogue = ["Km", "Date", "Quantity", "Net", "Vehicle", "Product"];

    private readonly List<Column> _columns = [];

    protected override Component? HeadAssets => Markup.Title["report columns"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div[
            Ui.Button.Id("add").OnClick(Add)[Lucide.Plus, "Add columns"],
            _columns.Count == 0 ? P["No column yet."] : Table()
        ];

    private Component Table() =>
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[Ui.TableHead["Column"], Ui.TableHead["Group"], Ui.TableHead["Sum"], Ui.TableHead["Sums"], Ui.TableHead["Actions"]]],
            Ui.TableBody[_columns.Select(column => Ui.TableRow.Key("column-" + column.Id)[
                Ui.TableCell[column.Name],
                Ui.TableCell[column.Name is "Vehicle" or "Product" ? Tick(column.Group, _ => Regroup(column), "Group: " + column.Name) : null],
                Ui.TableCell[column.Summable ? Tick(column.Sum, on => column.Sum = on, "Sum: " + column.Name) : null],
                Ui.TableCell[column.Group ? Ui.Combobox.Bind(() => column.Sums).Items(_columns.Where(static c => c.Summable).Select(static c => c.Name).ToList()) : null],
                Ui.TableCell[
                    Ui.Button.Ghost.IconSm.Aria("label", "Up: " + column.Name).Disabled(Kind(column)[0] == column).OnClick(() => Swap(column, -1))[Lucide.ArrowUp],
                    Ui.Button.Ghost.IconSm.Aria("label", "Down: " + column.Name).Disabled(Kind(column)[^1] == column).OnClick(() => Swap(column, 1))[Lucide.ArrowDown],
                    Ui.Button.Ghost.IconSm.Aria("label", "Remove: " + column.Name).OnClick(() => _columns.Remove(column))[Lucide.Trash]
                ]
            ])]
        ];

    private static Component Tick(bool on, Action<bool> tick, string name) => Ui.Checkbox.Checked(on).OnCheckedChange(tick).Aria("label", name);

    private List<Column> Kind(Column column) => [.. _columns.Where(other => other.Group == column.Group)];

    private void Add()
    {
        _columns.AddRange(Catalogue.Select(static (name, id) => new Column(id + 1, name)));
        Arrange();
    }

    private void Regroup(Column column)
    {
        column.Group = !column.Group;
        Arrange();
    }

    private void Swap(Column column, int by)
    {
        var kind = Kind(column);
        var neighbour = kind[kind.IndexOf(column) + by];
        (_columns[_columns.IndexOf(column)], _columns[_columns.IndexOf(neighbour)]) = (neighbour, column);
    }

    private void Arrange()
    {
        var arranged = _columns.OrderByDescending(static column => column.Group).ToList();
        _columns.Clear();
        _columns.AddRange(arranged);
    }

    private sealed class Column(int id, string name)
    {
        public int Id { get; } = id;

        public string Name { get; } = name;

        public bool Summable => Name is "Quantity" or "Net";

        public bool Group { get; set; }

        public bool Sum { get; set; }

        public List<string> Sums { get; set; } = [];
    }
}
