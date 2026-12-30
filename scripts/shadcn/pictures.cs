#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// The pilot's pictures and its one journey, over the running sample.
//   dotnet run scripts/shadcn/pictures.cs -- <url> <nova | vega | today> <out dir>
using System.Text.RegularExpressions;
using Microsoft.Playwright;

var (url, look, folder) = (args[0], args[1], Directory.CreateDirectory(args[2]).FullName);
using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var failed = 0;

foreach (var (language, width, dark) in new[] { ("en", 1280, false), ("en", 1280, true), ("en", 390, false), ("en", 390, true), ("hu", 1280, false) })
{
    var name = $"{look}-{width}{(dark ? "-dark" : "")}{(language == "hu" ? "-hu" : "")}";
    var page = await Open(language, width, dark);
    await Try(name, page, async () =>
    {
        await page.GotoAsync(url + "/senders");
        await page.GetByRole(AriaRole.Row).Nth(1).WaitForAsync();
        await Shot(page, name + "-list");
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^(Actions|Műveletek)") }).First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem).First.HoverAsync();
        await Shot(page, name + "-menu");
        await page.GetByRole(AriaRole.Menuitem).First.ClickAsync();
        await page.GetByRole(AriaRole.Dialog).WaitForAsync();
        await Shot(page, name + "-form");
        var town = page.GetByRole(AriaRole.Combobox, new() { NameRegex = new Regex("^(Town|Település)") });
        await town.ClickAsync();
        await page.GetByRole(AriaRole.Option).Nth(3).WaitForAsync();
        await Shot(page, name + "-form-town");
    });
    await page.CloseAsync();
}

if (look != "today")
{
    var page = await Open("en", 1280, false);
    await Try(look + "-journey", page, () => Journey(page));
    await Try(look + "-short-list", page, async () =>
    {
        await page.GotoAsync(url + "/senders-short");
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Actions") }).First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" }).ClickAsync();
        await page.GetByRole(AriaRole.Alertdialog, new() { Name = "Delete this sender?" }).GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await page.GotoAsync(url + "/senders/5/update-parts");
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Change sender" }).WaitForAsync();
        await Shot(page, look + "-parts-form");
    });
    foreach (var doc in new[] { "button", "field", "input", "label" })
    {
        await page.GotoAsync($"{url}/docs/{doc}");
        await page.ScreenshotAsync(new() { Path = $"{folder}/{look}-docs-{doc}.png", FullPage = true });
        File.WriteAllLines($"{folder}/{look}-docs-{doc}.txt", await page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('[data-example]')].map(e => e.dataset.example + '\\t' + e.innerHTML.replace(/[\\n\\t]/g, ' '))"));
    }
}

Console.WriteLine($"RESULT {look}: {(failed == 0 ? "ok" : failed + " failed")}");
return failed == 0 ? 0 : 1;

// By the keyboard and by the names a screen reader hears: change, be refused, find a town, pick a day, be asked before leaving, save.
async Task Journey(IPage page)
{
    await page.GotoAsync(url + "/senders/3/update");
    var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Change sender" });
    await sheet.WaitForAsync();
    var name = sheet.GetByRole(AriaRole.Textbox, new() { Name = "Name", Exact = true });
    await Said("the name is required", await name.GetAttributeAsync("aria-required") == "true");
    await Said("the contract can't be changed", await sheet.GetByRole(AriaRole.Textbox, new() { Name = "Contract" }).GetAttributeAsync("readonly") is not null);

    // Refused by the server: under its field, named by it.
    await name.FillAsync("Szabó Béla");
    await sheet.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
    var alert = sheet.GetByRole(AriaRole.Alert);
    await alert.First.WaitForAsync();
    await Said("the refusal is the server's: " + await alert.First.InnerTextAsync(), (await alert.First.InnerTextAsync()).Contains("Another sender", StringComparison.Ordinal));
    await Said("the name is invalid", await name.GetAttributeAsync("aria-invalid") == "true");
    await Said("and described by the refusal", (await name.GetAttributeAsync("aria-describedby"))?.Contains(await alert.First.GetAttributeAsync("id") ?? "?", StringComparison.Ordinal) == true);
    await Shot(page, look + "-refused");
    await name.FillAsync("Szabó Ilona");

    // A town out of five thousand, by typing and the arrows.
    var town = sheet.GetByRole(AriaRole.Combobox, new() { NameRegex = new Regex("^Town") });
    await town.ClickAsync();
    await town.FillAsync("Dunaliget");
    await page.GetByRole(AriaRole.Option).Filter(new() { HasText = "Dunaliget" }).First.WaitForAsync();
    await page.WaitForTimeoutAsync(400);
    await page.Keyboard.PressAsync("ArrowDown");
    await page.Keyboard.PressAsync("Enter");
    await page.WaitForTimeoutAsync(400);
    await Said("the town is picked by keys: " + await town.InputValueAsync(), (await town.InputValueAsync()).StartsWith("Dunaliget", StringComparison.Ordinal));

    // A day by the calendar button.
    var day = sheet.GetByRole(AriaRole.Button, new() { Name = "Pick-up day" });
    await day.ClickAsync();
    await page.GetByRole(AriaRole.Grid).First.WaitForAsync();
    await Shot(page, look + "-calendar");
    await page.GetByRole(AriaRole.Gridcell).Filter(new() { HasText = "15" }).First.GetByRole(AriaRole.Button).ClickAsync();
    await page.WaitForTimeoutAsync(400);
    await Said("the day is picked: " + await day.InnerTextAsync(), (await day.InnerTextAsync()).Contains("15", StringComparison.Ordinal));

    // Asked before the typed name is lost.
    await page.Keyboard.PressAsync("Escape");
    var question = page.GetByRole(AriaRole.Alertdialog, new() { Name = "Leave without saving?" });
    await question.WaitForAsync();
    await Shot(page, look + "-leave");
    await question.GetByRole(AriaRole.Button, new() { Name = "Stay" }).ClickAsync();
    await Said("the form is still there", await name.InputValueAsync() == "Szabó Ilona");
    await sheet.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
    await page.WaitForURLAsync("**/senders");
    await page.GetByRole(AriaRole.Cell, new() { Name = "Szabó Ilona", Exact = true }).WaitForAsync();

    // The delete asks, and its button deletes.
    await page.GetByRole(AriaRole.Button, new() { Name = "Actions: Szabó Ilona" }).FocusAsync();
    await page.Keyboard.PressAsync("Enter");
    await page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" }).ClickAsync();
    var sure = page.GetByRole(AriaRole.Alertdialog, new() { Name = "Delete this sender?" });
    await sure.WaitForAsync();
    await Shot(page, look + "-delete");
    await sure.GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();
    await page.GetByRole(AriaRole.Cell, new() { Name = "Szabó Ilona", Exact = true }).WaitForAsync(new() { State = WaitForSelectorState.Detached });
}

Task Said(string what, bool holds)
{
    Console.WriteLine($"RESULT {look} {(holds ? "holds" : "FAILS")}: {what}");
    failed += holds ? 0 : 1;
    return Task.CompletedTask;
}

async Task Try(string name, IPage page, Func<Task> steps)
{
    try
    {
        await steps();
    }
    catch (Exception why) when (why is PlaywrightException or TimeoutException)
    {
        failed++;
        Console.WriteLine($"RESULT {name} FAILS: {string.Join(" | ", why.Message.Split('\n').Take(4))}");
        try { await page.ScreenshotAsync(new() { Path = $"{folder}/{name}-failed.png" }); } catch (TimeoutException) { }
    }
}

async Task<IPage> Open(string language, int width, bool dark)
{
    var context = await browser.NewContextAsync(new() { Locale = language == "hu" ? "hu-HU" : "en-GB", ViewportSize = new() { Width = width, Height = width == 390 ? 844 : 900 }, DeviceScaleFactor = width == 390 ? 2 : 1, ReducedMotion = ReducedMotion.Reduce });
    context.SetDefaultTimeout(8000);
    if (dark)
    {
        await context.AddInitScriptAsync("const d = () => { const h = document.documentElement; if (h && !h.classList.contains('dark')) h.classList.add('dark'); }; d(); new MutationObserver(d).observe(document, {childList: true, subtree: true, attributes: true, attributeFilter: ['class']});");
    }

    return await context.NewPageAsync();
}

async Task Shot(IPage page, string name)
{
    await page.WaitForTimeoutAsync(350);
    await page.ScreenshotAsync(new() { Path = $"{folder}/{name}.png" });
    if (name.Contains("1280-form", StringComparison.Ordinal))
    {
        File.WriteAllText($"{folder}/{name}.html", await page.ContentAsync());
    }
}
