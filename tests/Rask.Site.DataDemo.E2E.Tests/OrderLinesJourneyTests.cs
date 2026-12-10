using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using static Rask.Site.DataDemo.E2E.Tests.DemoJourney;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>
///     The tutorial's order, in the data demo: an aggregate with verbs and no <c>Update</c>, its lines drawn by hand over
///     <c>Order.ChangeCustomerRequest</c> — <c>r.Lines.Select(row => Div[…])</c>. One save sets the rows against the lines
///     the order holds and calls <c>RemoveLine</c>, <c>AddLine</c> and <c>ChangeLine</c> for what moved; a row
///     marked removed stays drawn until it is undone; a verb's refusal is told under the row's own control; once shipped,
///     nothing changes.
/// </summary>
public sealed class OrderLinesJourneyTests(PlaywrightFixture playwright, DataDemoHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<DataDemoHost>
{
    // Present, whatever it is spelled as.
    private static readonly Regex Any = new(".*");

    private static readonly LocatorAssertionsToHaveValueOptions Reloaded = new() { Timeout = 60_000 };

    [Fact]
    public async Task An_orders_hand_drawn_lines_are_added_changed_removed_and_undone_in_one_save_refused_under_their_row_and_closed_once_shipped()
    {
        await using var journey = await StartAsync(playwright, host, nameof(OrderLinesJourneyTests));
        var page = journey.Page;
        var lines = page.Locator(".order-line");

        await journey.StepAsync("the seeded order shows a row per line, a stored line's product read-only by itself", async () =>
        {
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Placed", Text);
            await Expect(Field(page, 0, "Product")).ToHaveValueAsync("Tea", new() { Timeout = 15_000 });
            await Expect(Field(page, 0, "Quantity")).ToHaveValueAsync("2");
            await Expect(Field(page, 1, "Product")).ToHaveValueAsync("Scones");
            await Expect(Field(page, 1, "Quantity")).ToHaveValueAsync("6");
            await Expect(Field(page, 0, "Product")).ToHaveAttributeAsync("readonly", Any);
            await Expect(Field(page, 0, "Quantity")).Not.ToHaveAttributeAsync("readonly", Any);
        });

        await journey.StepAsync("a row marked removed stays drawn, struck through, and undoing it keeps the line", async () =>
        {
            await lines.Nth(0).Locator(".remove-line").ClickAsync();
            await Expect(lines.Nth(0)).ToHaveClassAsync("order-line removed");
            await Expect(Field(page, 0, "Quantity")).ToHaveAttributeAsync("readonly", Any);
            await lines.Nth(0).Locator(".undo-line").ClickAsync();
            await Expect(lines.Nth(0)).ToHaveClassAsync("order-line");
        });

        await journey.StepAsync("one save renames the customer, changes one line, removes one and adds one", async () =>
        {
            await page.FillAsync("#order-customer", "Grace Hopper");
            await Field(page, 0, "Quantity").FillAsync("3");
            await lines.Nth(1).Locator(".remove-line").ClickAsync();
            await page.ClickAsync("#add-line");
            await Expect(lines).ToHaveCountAsync(3, Count);
            await Field(page, 2, "Product").FillAsync("Jam");
            await Field(page, 2, "Quantity").FillAsync("1");
            await page.ClickAsync("#save-order");

            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-customer")).ToHaveValueAsync("Grace Hopper", Reloaded);
            await Expect(lines).ToHaveCountAsync(2, Count);
            await Expect(Field(page, 0, "Product")).ToHaveValueAsync("Tea");
            await Expect(Field(page, 0, "Quantity")).ToHaveValueAsync("3");
            await Expect(Field(page, 1, "Product")).ToHaveValueAsync("Jam");
            await Expect(Field(page, 1, "Quantity")).ToHaveValueAsync("1");
        });

        await journey.StepAsync("a line ChangeLine refuses is told under its own control, and nothing of the save is kept", async () =>
        {
            await page.FillAsync("#order-customer", "Nobody");
            await Field(page, 1, "Quantity").FillAsync("0");
            await page.ClickAsync("#save-order");

            await Expect(lines.Nth(1)).ToContainTextAsync("A line holds at least one.", new() { Timeout = 15_000 });
            await Expect(lines.Nth(0)).Not.ToContainTextAsync("A line holds at least one.");
            await Expect(Field(page, 1, "Quantity")).ToHaveAttributeAsync("aria-invalid", "true");

            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-customer")).ToHaveValueAsync("Grace Hopper", Reloaded);
            await Expect(Field(page, 1, "Quantity")).ToHaveValueAsync("1");
        });

        await journey.StepAsync("every line removed is refused by the order's own rule, asked of what the verbs left", async () =>
        {
            await lines.Nth(0).Locator(".remove-line").ClickAsync();
            await lines.Nth(1).Locator(".remove-line").ClickAsync();
            await page.ClickAsync("#save-order");

            await Expect(page.Locator("#order-refused")).ToContainTextAsync("An order has at least one line.", new() { Timeout = 15_000 });
            await KeepAndReloadAsync(page);
            await Expect(Field(page, 1, "Product")).ToHaveValueAsync("Jam", Reloaded);
        });

        await journey.StepAsync("Ship's request never touches the rows and calls no verb; shipped, the order refuses every change its rows would make", async () =>
        {
            await page.ClickAsync("#ship-order");
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Shipped", Text);

            // Read fresh, so the form holds the version the shipping wrote; the lines are as they were.
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Shipped", new() { Timeout = 60_000 });
            await Expect(lines).ToHaveCountAsync(2, Count);
            await Field(page, 0, "Quantity").FillAsync("5");
            await page.ClickAsync("#save-order");

            await Expect(page.Locator("#order-refused")).ToContainTextAsync("This order has already shipped.", new() { Timeout = 15_000 });
            await KeepAndReloadAsync(page);
            await Expect(Field(page, 0, "Quantity")).ToHaveValueAsync("3", Reloaded);
        });
    }

    // A row's control by the path it posts under: `Lines[1].Quantity`.
    private static ILocator Field(IPage page, int row, string member) => page.Locator($"[name='Lines[{row}].{member}']");
}
