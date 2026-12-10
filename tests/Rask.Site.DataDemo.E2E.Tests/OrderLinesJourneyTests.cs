using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using static Rask.Site.DataDemo.E2E.Tests.DemoJourney;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>
///     The tutorial's order, in the data demo: an aggregate with verbs and no <c>Update</c>, its lines edited as rows on
///     <c>Form.For(Order.ChangeCustomer, id)</c>. One save sets the rows against the lines as they were opened and calls
///     <c>AddLine</c>, <c>ChangeLine</c> and <c>RemoveLine</c> for what moved; a verb's refusal is told under its row; once
///     shipped, nothing changes.
/// </summary>
public sealed class OrderLinesJourneyTests(PlaywrightFixture playwright, DataDemoHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<DataDemoHost>
{
    [Fact]
    public async Task An_orders_lines_are_added_changed_and_removed_in_one_save_refused_under_their_row_and_closed_once_shipped()
    {
        await using var journey = await StartAsync(playwright, host, nameof(OrderLinesJourneyTests));
        var page = journey.Page;

        await journey.StepAsync("the seeded order shows a row per line, the saved lines' product fixed", async () =>
        {
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Placed", new() { Timeout = 15_000 });
            await Expect(page.Locator("#line-product-0")).ToHaveValueAsync("Tea", new() { Timeout = 15_000 });
            await Expect(page.Locator("#line-quantity-0")).ToHaveValueAsync("2");
            await Expect(page.Locator("#line-product-1")).ToHaveValueAsync("Scones");
            await Expect(page.Locator("#line-quantity-1")).ToHaveValueAsync("6");
            await Expect(page.Locator("#line-product-0")).ToBeDisabledAsync();
        });

        await journey.StepAsync("one save renames the customer, changes one line, removes one and adds one", async () =>
        {
            await page.FillAsync("#order-customer", "Grace Hopper");
            await page.FillAsync("#line-quantity-0", "3");
            await page.ClickAsync("#remove-line-1");
            await Expect(page.Locator("#line-product-1")).ToHaveCountAsync(0, Count);
            await page.ClickAsync("#add-line");
            await page.FillAsync("#line-product-1", "Jam");
            await page.FillAsync("#line-quantity-1", "1");
            await page.ClickAsync("#save-order");

            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-customer")).ToHaveValueAsync("Grace Hopper", new() { Timeout = 60_000 });
            await Expect(page.Locator("#line-product-0")).ToHaveValueAsync("Tea");
            await Expect(page.Locator("#line-quantity-0")).ToHaveValueAsync("3");
            await Expect(page.Locator("#line-product-1")).ToHaveValueAsync("Jam");
            await Expect(page.Locator("#line-quantity-1")).ToHaveValueAsync("1");
            await Expect(page.Locator("#line-product-2")).ToHaveCountAsync(0, Count);
        });

        await journey.StepAsync("a line ChangeLine refuses is told under its own row, and nothing of the save is kept", async () =>
        {
            await page.FillAsync("#order-customer", "Nobody");
            await page.FillAsync("#line-quantity-1", "0");
            await page.ClickAsync("#save-order");

            await Expect(page.Locator("#line-quantity-1-error")).ToContainTextAsync("A line holds at least one.", new() { Timeout = 15_000 });
            await Expect(page.Locator("#line-quantity-0-error")).ToBeHiddenAsync();

            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-customer")).ToHaveValueAsync("Grace Hopper", new() { Timeout = 60_000 });
            await Expect(page.Locator("#line-quantity-1")).ToHaveValueAsync("1");
        });

        await journey.StepAsync("every line taken away is refused by the order's own rule, asked of what the verbs left", async () =>
        {
            await page.ClickAsync("#remove-line-1");
            await page.ClickAsync("#remove-line-0");
            await Expect(page.Locator("#line-product-0")).ToHaveCountAsync(0, Count);
            await page.ClickAsync("#save-order");

            await Expect(page.Locator("#order-refused")).ToContainTextAsync("An order has at least one line.", new() { Timeout = 15_000 });
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#line-product-1")).ToHaveValueAsync("Jam", new() { Timeout = 60_000 });
        });

        await journey.StepAsync("shipped, the order refuses every change its rows would make", async () =>
        {
            await page.ClickAsync("#ship-order");
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Shipped", new() { Timeout = 15_000 });

            // Read fresh, so the form holds the version the shipping wrote.
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#order-status")).ToHaveTextAsync("Shipped", new() { Timeout = 60_000 });
            await page.FillAsync("#line-quantity-0", "5");
            await page.ClickAsync("#save-order");

            await Expect(page.Locator("#order-refused")).ToContainTextAsync("This order has already shipped.", new() { Timeout = 15_000 });
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#line-quantity-0")).ToHaveValueAsync("3", new() { Timeout = 60_000 });
        });
    }
}
