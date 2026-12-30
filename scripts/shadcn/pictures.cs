#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// The pilot's pictures and its one journey, over the running sample.
//   dotnet run scripts/shadcn/pictures.cs -- <url> <nova | vega | today> <out dir> [only these journeys, a regular expression over their names]
using System.Text.RegularExpressions;
using Microsoft.Playwright;

var (url, look, folder) = (args[0], args[1], Directory.CreateDirectory(args[2]).FullName);
using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var only = new Regex(args.Length > 3 ? $"^({args[3]})$" : "");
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
    foreach (var file in Directory.EnumerateFiles("tests/Rask.Ui.Sample/Docs/Generated", "*.md").Order(StringComparer.Ordinal))
    {
        var doc = Path.GetFileNameWithoutExtension(file);
        await Try($"{look}-docs-{doc}", page, async () =>
        {
            var answer = await page.GotoAsync($"{url}/docs/{doc}");
            await Said($"the page of {doc} answers", answer?.Ok == true);
            await page.ScreenshotAsync(new() { Path = $"{folder}/{look}-docs-{doc}.png", FullPage = true });
            File.WriteAllLines($"{folder}/{look}-docs-{doc}.txt", await page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('[data-example]')].map(e => e.dataset.example + '\\t' + e.innerHTML.replace(/[\\n\\t]/g, ' '))"));
        });
    }

    var parts = await Open("en", 1280, false);
    foreach (var (name, journey) in new (string, Func<IPage, Task>)[] { ("tabs", Tabs), ("lists", Lists), ("picks", Picks), ("amounts", Amounts), ("days", Days), ("own-days", DaysOfOnesOwn), ("otp", Otp), ("command", Commands), ("toggles", Toggles), ("sliders", Sliders), ("hover", Hover), ("context", ContextMenus), ("menubar", Menubars), ("accordion", Accordion), ("collapsible", Collapsible), ("tooltip", Tooltip), ("menu", Menu), ("radio", Radio), ("dialog", Dialogs), ("avatar", Avatar) })
    {
        await Try($"{look}-{name}", parts, () => journey(parts));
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

    // A day from the calendar, by its field's arrow.
    var day = sheet.GetByRole(AriaRole.Textbox, new() { Name = "Pick-up day" });
    await day.FocusAsync();
    await page.Keyboard.PressAsync("ArrowDown");
    await page.GetByRole(AriaRole.Grid).First.WaitForAsync();
    await Shot(page, look + "-calendar");
    var caption = page.Locator("[data-slot=popover-content]:popover-open [role=status]");
    var month = await caption.InnerTextAsync();
    await page.Locator("[data-slot=popover-content]:popover-open button[tabindex='0']").FocusAsync();
    var on = await page.EvaluateAsync<string>("document.activeElement.dataset.day");
    await page.Keyboard.PressAsync("ArrowRight");
    await Said("the arrow goes to the next day", await page.EvaluateAsync<string>("document.activeElement.dataset.day") != on);
    await page.Keyboard.PressAsync("PageDown");
    await Said("PageDown turns the month: " + await caption.InnerTextAsync(), await caption.InnerTextAsync() != month);
    await Said("and keeps the focus on a day", await page.EvaluateAsync<bool>("!!document.activeElement.dataset.day"));
    await page.Keyboard.PressAsync("PageUp");
    await page.GetByRole(AriaRole.Gridcell).Filter(new() { HasText = "15" }).First.GetByRole(AriaRole.Button).ClickAsync();
    await page.WaitForTimeoutAsync(400);
    await Said("the day is picked: " + await day.InputValueAsync(), (await day.InputValueAsync()).Contains("15", StringComparison.Ordinal));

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

// A select by its keys and letters, a combobox typed into before its list is open, and one of several answers.
async Task Lists(IPage page)
{
    await page.GotoAsync(url + "/docs/select");
    var select = Example(page, "select-demo").GetByRole(AriaRole.Combobox);
    var words = select.Locator("[data-slot=select-value]");
    await Assert("a class at the call site sets the select's width", () => select.EvaluateAsync<string?>("e => getComputedStyle(e).width"), "192px");
    await select.FocusAsync();
    await page.Keyboard.PressAsync("ArrowDown");
    await Assert("the arrow opens the select", () => select.GetAttributeAsync("aria-expanded"), "true");
    await page.Keyboard.PressAsync("End");
    await page.Keyboard.PressAsync("Enter");
    await Assert("End and Enter choose the last row", async () => await words.InnerTextAsync(), "Pineapple");
    await page.Keyboard.PressAsync("ArrowDown");
    await page.Keyboard.PressAsync("b");
    await page.Keyboard.PressAsync("Enter");
    await Assert("a letter goes to the row that starts with it", async () => await words.InnerTextAsync(), "Banana");
    await page.Keyboard.PressAsync("ArrowDown");
    await Shot(page, look + "-select-open");
    await Over("the chosen row stands over the trigger's words");
    // Picked, shut and opened again before the browser has told anybody that it was shut.
    await select.EvaluateAsync("e => { const list = document.getElementById(e.getAttribute('popovertarget')); [...list.querySelectorAll('[role=option]')].at(-1).click(); if (list.matches(':popover-open')) list.hidePopover(); list.showPopover(); }");
    await Assert("a pick and a second look in one moment", async () => await words.InnerTextAsync(), "Pineapple");
    await Over("so does the one picked since");
    await page.Keyboard.PressAsync("Escape");
    await Assert("Escape shuts it", () => select.GetAttributeAsync("aria-expanded"), "false");

    async Task Over(string what)
    {
        var (over, says) = (await Example(page, "select-demo").Locator("[role=option][aria-selected=true] > :first-child").BoundingBoxAsync(), await words.BoundingBoxAsync());
        await Said($"{what}: {over!.X - says!.X:0.#}, {over.Y + over.Height / 2 - says.Y - says.Height / 2:0.#} off", Math.Abs(over.X - says.X) < 1.5 && Math.Abs(over.Y + over.Height / 2 - says.Y - says.Height / 2) < 1.5);
    }

    await page.GotoAsync(url + "/docs/combobox");
    var box = Example(page, "combobox-basic").GetByRole(AriaRole.Combobox);
    await box.FocusAsync();
    await page.Keyboard.TypeAsync("sv");
    await Assert("typing opens the list", () => box.GetAttributeAsync("aria-expanded"), "true");
    await Shot(page, look + "-combobox-open");
    await page.Keyboard.PressAsync("Enter");
    await Assert("Enter picks the row found", async () => await box.InputValueAsync(), "SvelteKit");
    await box.FocusAsync();
    await page.Keyboard.TypeAsync("zzz");
    await Example(page, "combobox-basic").Locator("[data-slot=combobox-empty]").WaitForAsync();
    await page.Keyboard.PressAsync("Tab");
    await Assert("Tab leaves with the answer", async () => await box.InputValueAsync(), "SvelteKit");

    var many = Example(page, "combobox-multiple");
    var chips = many.Locator("[data-slot=combobox-chip]");
    await many.GetByRole(AriaRole.Combobox).ClickAsync();
    await many.GetByRole(AriaRole.Option, new() { Name = "Remix" }).ClickAsync();
    await Assert("a second answer is a second chip", async () => string.Join(' ', await chips.AllInnerTextsAsync()).Trim(), "Next.js Remix");
    await Shot(page, look + "-combobox-chips");
    await page.Keyboard.PressAsync("Backspace");
    await Assert("Backspace takes the last one off", async () => string.Join(' ', await chips.AllInnerTextsAsync()).Trim(), "Next.js");
}

// What a pick says before the page has answered it: the page's handlers wait until another page lets them go.
async Task Picks(IPage page)
{
    var gate = await page.Context.NewPageAsync();
    await gate.GotoAsync(url + "/picks/answers");
    await page.GotoAsync(url + "/picks");
    var select = page.GetByLabel("Dessert");
    var words = select.Locator("[data-slot=select-value]");
    var field = page.GetByLabel("Starter");
    var several = page.Locator("[data-slot=combobox-chips]");
    async Task<string?> Chips() => string.Join(' ', (await several.Locator("[data-slot=combobox-chip]:visible").AllInnerTextsAsync()).Select(static t => t.Trim()));
    async Task Now(string what) => await gate.GetByRole(AriaRole.Button, new() { Name = what }).ClickAsync();
    async Task Waits(bool on) => await Assert(on ? "the answers wait" : "the answers go", () => gate.Locator("output").TextContentAsync()!, on ? "held" : "free");
    async Task Pick(ILocator opens, string row)
    {
        await opens.ClickAsync();
        await page.Locator("[popover]:popover-open").GetByRole(AriaRole.Option, new() { Name = row }).ClickAsync();
    }

    await Now("Hold");
    await Waits(true);
    await Pick(select, "Banana");
    await Assert("a pick is said before its answer", async () => await words.InnerTextAsync(), "Banana");
    await Pick(field, "Banana");
    await Assert("in a combobox too", async () => await field.InputValueAsync(), "Banana");
    await several.GetByRole(AriaRole.Combobox).ClickAsync();
    var rows = page.Locator("[popover]:popover-open");
    await rows.GetByRole(AriaRole.Option, new() { Name = "Banana" }).ClickAsync();
    await Assert("and as a chip", Chips, "Apple Banana");
    await Shot(page, look + "-picks-sent");
    await rows.GetByRole(AriaRole.Option, new() { Name = "Apple" }).ClickAsync();
    await Assert("a chip goes at once", Chips, "Banana");
    await Now("Answer");
    await Waits(false);
    await page.WaitForFunctionAsync("() => !document.querySelector('[data-rask-list-coming]')");
    await Assert("the answers stand: the select's", async () => await words.InnerTextAsync(), "Banana");
    await Assert("the combobox's", async () => await field.InputValueAsync(), "Banana");
    await Assert("the chips", Chips, "Banana");
    await page.Keyboard.PressAsync("Escape");

    await Now("Hold");
    await Waits(true);
    await Pick(select, "Carrot");
    await Assert("one that will be refused is said as well", async () => await words.InnerTextAsync(), "Carrot");
    await Pick(field, "Carrot");
    await Assert("in the combobox", async () => await field.InputValueAsync(), "Carrot");
    await several.GetByRole(AriaRole.Combobox).ClickAsync();
    await rows.GetByRole(AriaRole.Option, new() { Name = "Carrot" }).ClickAsync();
    await Assert("and as a chip that will be refused", Chips, "Banana Carrot");
    await Now("Answer");
    await Assert("refused, the select says the old one", async () => await words.InnerTextAsync(), "Banana");
    await Assert("so does the combobox", async () => await field.InputValueAsync(), "Banana");
    await Assert("and the chip is gone", Chips, "Banana");
    await gate.CloseAsync();
}

// Amounts grouped as they are typed, in the marks of the reader's language, and a year as it is.
async Task Amounts(IPage page)
{
    foreach (var (language, decimals, group) in new[] { ("en", ".", ","), ("hu", ",", "\u00a0") })
    {
        var own = await Open(language, 390, false);
        await own.GotoAsync(url + "/amounts");
        var (weight, price, year) = (own.Locator("input").Nth(0), own.Locator("[data-slot=input-group] input"), own.Locator("input[type=number]"));
        await weight.ClickAsync();
        await own.Keyboard.TypeAsync("1234567" + decimals + "25");
        await Assert($"{language}: a decimal is grouped as it is typed", async () => Plain(await weight.InputValueAsync()), Plain($"1{group}234{group}567{decimals}25"));
        await price.ClickAsync();
        await own.Keyboard.TypeAsync("9876");
        await year.FillAsync("2027");
        await own.Keyboard.PressAsync("Tab");
        await Assert($"{language}: what was typed is what is held", async () => Regex.Replace(await own.Locator("output").InnerTextAsync(), @" ...\|\d+$", ""), "1234567.25|9876"); // the year waits for the next action, as any bound field
        await Assert($"{language}: money is grouped as well", async () => Plain(await price.InputValueAsync()), Plain($"9{group}876"));
        await own.Locator("[data-slot=input-group] select").SelectOptionAsync("USD");
        await Assert($"{language}: another currency keeps the amount", async () => await own.Locator("output").InnerTextAsync(), "1234567.25|9876 USD|2027");
        // Picked and typed on: the amount leaves before the page has answered the currency.
        await own.Locator("[data-slot=input-group] select").SelectOptionAsync("EUR");
        await price.FillAsync("55");
        await own.Keyboard.PressAsync("Tab");
        await Assert($"{language}: an amount typed right after its currency is in it", async () => await own.Locator("output").InnerTextAsync(), "1234567.25|55 EUR|2027");
        await Said($"{language}: a year has no groups", await year.InputValueAsync() == "2027");
        await Shot(own, $"{look}-amounts-{language}");
        await own.CloseAsync();
    }

    // Whichever space the language groups with.
    static string Plain(string text) => Regex.Replace(text, @"\s", " ");
}

// Days typed as the reader writes them, picked by keys and by the pointer, and a moment in two parts.
async Task Days(IPage page)
{
    foreach (var (language, typed, shown, next) in new[] { ("en", "05012027", "05/01/2027", "06/01/2027"), ("hu", "20270105", "2027. 01. 05.", "2027. 01. 06.") })
    {
        var own = await Open(language, 1280, false);
        await own.GotoAsync(url + "/days");
        var output = own.Locator("output");
        async Task<string?> Held(int part) => (await output.InnerTextAsync()).Split('|')[part];
        var (pickup, due) = (own.GetByLabel("Pick-up day", new() { Exact = true }), own.GetByLabel("Due", new() { Exact = true }));
        await pickup.ClickAsync();
        await own.Keyboard.TypeAsync(typed);
        await own.Keyboard.PressAsync("Tab");
        await Assert($"{language}: a day typed in digits is held as the field is left", () => Held(0), "2027-01-05");
        await Assert($"{language}: and spelled out", async () => await pickup.InputValueAsync(), shown);

        // Typed, then straight into the calendar by the arrow: it is on the day typed.
        await pickup.FillAsync("2027-03-09");
        await own.Keyboard.PressAsync("ArrowDown");
        await Assert($"{language}: the arrow opens the calendar on the day just typed", () => own.EvaluateAsync<string?>("() => document.activeElement.closest('[data-date]')?.dataset.date"), "2027-03-09");
        await Shot(own, $"{look}-days-open-{language}");
        await own.Keyboard.PressAsync("ArrowRight");
        await own.Keyboard.PressAsync("Enter");
        await Assert($"{language}: a day picked by keys is held", () => Held(0), "2027-03-10");
        await Assert($"{language}: and the calendar goes", async () => (await own.Locator("[popover]:popover-open").CountAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture), "0");

        await pickup.FillAsync("holnap");
        await own.Keyboard.PressAsync("Tab");
        await own.GetByRole(AriaRole.Alert).First.WaitForAsync();
        await Assert($"{language}: what is no day is said, and stays to be put right", async () => await pickup.InputValueAsync(), "holnap");
        await Assert($"{language}: the day before stands", () => Held(0), "2027-03-10");
        await Shot(own, $"{look}-days-refused-{language}");
        await pickup.FillAsync("");
        await own.Keyboard.PressAsync("Tab");
        await Assert($"{language}: emptied is no day", () => Held(0), "");
        await Assert($"{language}: and nothing is said", async () => (await own.GetByRole(AriaRole.Alert).CountAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture), "0");

        await own.Locator("[data-slot=field]", new() { Has = due }).GetByRole(AriaRole.Button).ClickAsync();
        await own.Locator("[popover]:popover-open [data-date='2027-01-06'] button").ClickAsync();
        await Assert($"{language}: a day picked by the pointer stands in the field", async () => await due.InputValueAsync(), next);

        // The time first: it waits for its day.
        var moment = own.Locator("[data-slot=field]", new() { Has = own.GetByLabel("Handed in", new() { Exact = true }) });
        await moment.Locator("input[type=time]").FillAsync("10:30");
        await moment.Locator("[data-rask-day-typed]").FillAsync("2027-01-05");
        await own.Keyboard.PressAsync("Tab");
        await Assert($"{language}: a time typed before its day is kept", () => Held(2), "2027-01-05T10:30");
        await Assert($"{language}: and shown", async () => await moment.Locator("input[type=time]").InputValueAsync(), "10:30");
        await Shot(own, $"{look}-days-{language}");

        await own.GetByRole(AriaRole.Button, new() { Name = "Stay" }).ClickAsync();
        await own.Locator("[popover]:popover-open").WaitForAsync();
        await Shot(own, $"{look}-days-range-{language}");
        await own.Keyboard.PressAsync("Escape");
        await own.GetByRole(AriaRole.Button, new() { Name = "Date of birth" }).ClickAsync();
        await own.Locator("[popover]:popover-open").WaitForAsync();
        await Shot(own, $"{look}-days-birth-{language}");
        await own.CloseAsync();
    }
}

// A page that draws more in a day than its number is asked for the months the reader turns to.
async Task DaysOfOnesOwn(IPage page)
{
    await page.GotoAsync(url + "/docs/calendar");
    var example = Example(page, "calendar-custom-days");
    var year = DateTime.Today.Year;
    await Assert("a day has its price", async () => await example.Locator($"td[data-date='{year}-12-10'] button").TextContentAsync(), "10$100");
    await example.GetByLabel("Month", new() { Exact = true }).SelectOptionAsync("3");
    await Assert("so has one of the month turned to", async () => await example.Locator($"td[data-date='{year}-03-31'] button").TextContentAsync(), "31" + (new DateTime(year, 3, 31).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "$120" : "$100"));
    await Said("a day of the month beside it has its number alone", !(await example.Locator("td[data-outside] button").AllTextContentsAsync()).Any(static words => words.Contains('$', StringComparison.Ordinal)));
    await example.Locator($"td[data-date='{year}-03-10'] button").ClickAsync();
    await example.Locator($"td[data-date='{year}-03-12'] button").ClickAsync();
    await Assert("picked, it is there still", async () => (await example.Locator("td[data-selected] button").AllTextContentsAsync()).Count(static words => words.Contains('$', StringComparison.Ordinal)).ToString(), "3");
    await Shot(page, $"{look}-calendar-custom-days");
}

async Task Otp(IPage page)
{
    await page.GotoAsync(url + "/docs/input-otp");
    var example = Example(page, "input-otp-controlled");
    var cells = example.Locator("[data-slot=input-otp-slot]");
    async Task<string?> Code() => string.Concat(await cells.EvaluateAllAsync<string[]>("all => all.map(e => e.value || '_')"));
    await cells.First.ClickAsync();
    await page.Keyboard.TypeAsync("12a4");
    await Assert("a code is typed from cell to cell", Code, "12a4__");
    await Assert("and heard as it is", async () => await example.GetByText("You entered:").CountAsync() == 1 ? await example.GetByText("You entered:").InnerTextAsync() : null, "You entered: 12a4");
    await page.Keyboard.PressAsync("Backspace");
    await page.Keyboard.PressAsync("Backspace");
    await Assert("Backspace steps back", Code, "12a___");
    await Shot(page, look + "-otp");
    var (first, second) = ((await cells.Nth(0).BoundingBoxAsync())!, (await cells.Nth(1).BoundingBoxAsync())!);
    await Said($"the cells stand side by side, {first.Width:0} by {first.Height:0}", Math.Abs(second.X - first.X - first.Width) < 1.5 && Math.Abs(first.Width - first.Height) < 1);
}

async Task Commands(IPage page)
{
    await page.GotoAsync(url + "/docs/command");
    var demo = Example(page, "command-demo").First;
    async Task<string?> Lit() => string.Join('|', (await demo.Locator("[role=option][data-active]").AllInnerTextsAsync()).Select(static t => t.Trim().Split('\n')[0]));
    async Task<string?> Shown() => string.Join('|', (await demo.Locator("[role=option]:visible").AllInnerTextsAsync()).Select(static t => t.Trim().Split('\n')[0]));
    await Assert("the first command is lit from the start", Lit, "Calendar");
    await demo.Locator("[data-slot=command-input]").ClickAsync();
    await page.Keyboard.PressAsync("ArrowDown");
    await page.Keyboard.PressAsync("ArrowDown");
    await Assert("the arrows step over one that is off", Lit, "Profile");
    await page.Keyboard.PressAsync("End");
    await Assert("End goes to the last", Lit, "Settings");
    await Shot(page, look + "-command");
    await page.Keyboard.TypeAsync("bil");
    await Assert("typing narrows", Shown, "Billing");
    await Assert("and lights the first left", Lit, "Billing");
    await Said("a heading with nothing under it goes", !await demo.GetByText("Suggestions").IsVisibleAsync());
    await page.Keyboard.TypeAsync("zz");
    await Assert("nothing found is said", async () => (await demo.Locator("[data-slot=command-empty]").IsVisibleAsync()).ToString(), "True");
    await Example(page, "command-basic").First.GetByRole(AriaRole.Button, new() { Name = "Open Menu" }).ClickAsync();
    var dialog = page.GetByRole(AriaRole.Dialog);
    await dialog.WaitForAsync();
    await page.Keyboard.TypeAsync("emo");
    await Assert("in a dialog it is typed into at once", async () => string.Join('|', (await dialog.Locator("[role=option]:visible").AllInnerTextsAsync()).Select(static t => t.Trim())), "Search Emoji");
    await Shot(page, look + "-command-dialog");
    await page.Keyboard.PressAsync("Escape");
}

async Task Toggles(IPage page)
{
    await page.GotoAsync(url + "/docs/toggle");
    var toggle = Example(page, "toggle-demo").GetByRole(AriaRole.Button);
    await toggle.ClickAsync();
    await Assert("a toggle stays pressed", () => toggle.GetAttributeAsync("data-rask-pressed"), "true");
    await Assert("and says so", () => toggle.GetAttributeAsync("aria-pressed"), "true");
    await page.GotoAsync(url + "/docs/toggle-group");
    var items = Example(page, "toggle-group-outline").GetByRole(AriaRole.Button);
    await items.Nth(1).ClickAsync();
    await Assert("one of a group is pressed", async () => string.Join(' ', await items.EvaluateAllAsync<string[]>("all => all.map(e => e.getAttribute('data-rask-pressed'))")), "false true");
    await page.Keyboard.PressAsync("ArrowLeft");
    await Assert("the arrow walks the group", () => page.EvaluateAsync<string?>("() => document.activeElement.textContent.trim()"), "All");
    await Said("which is one stop of the Tab key", string.Join(' ', await items.EvaluateAllAsync<string[]>("all => all.map(e => String(e.tabIndex))")) == "0 -1");
    await Shot(page, look + "-toggle-group");
}

async Task Sliders(IPage page)
{
    await page.GotoAsync(url + "/docs/slider");
    var slider = Example(page, "slider-controlled").Locator("[data-slot=slider]");
    var says = Example(page, "slider-controlled").Locator("span").First;
    await slider.ScrollIntoViewIfNeededAsync();
    var box = (await slider.BoundingBoxAsync())!;
    var y = box.Y + box.Height / 2;
    var track = (await slider.Locator("[data-slot=slider-track]").BoundingBoxAsync())!;
    await Said($"its track is drawn from end to end: {track.Width:0.#} by {track.Height:0.#}", track.Height >= 4 && Math.Abs(track.Width - box.Width) < 1);
    await page.Mouse.MoveAsync(box.X + box.Width * 0.3f, y);
    await page.Mouse.DownAsync();
    await page.Mouse.MoveAsync(box.X + box.Width * 0.5f, y, new() { Steps = 4 });
    var thumb = (await slider.Locator("[data-slot=slider-thumb]").First.BoundingBoxAsync())!;
    await Said($"the thumb is under the pointer: {thumb.X + thumb.Width / 2 - box.X - box.Width * 0.5:0.#} off", Math.Abs(thumb.X + thumb.Width / 2 - box.X - box.Width * 0.5) < box.Width * 0.06);
    await page.Mouse.UpAsync();
    await Assert("a thumb is dragged", async () => await says.InnerTextAsync(), "0.5, 0.7");
    await page.Keyboard.PressAsync("ArrowRight");
    await Assert("and goes on by the arrow", async () => await says.InnerTextAsync(), "0.6, 0.7");
    await page.Keyboard.PressAsync("End");
    await Assert("up to its neighbour", async () => await says.InnerTextAsync(), "0.7, 0.7");
    await Shot(page, look + "-slider");
    var standing = Example(page, "slider-vertical").Locator("[data-slot=slider]").First;
    await standing.ScrollIntoViewIfNeededAsync();
    var tall = (await standing.BoundingBoxAsync())!;
    await page.Mouse.ClickAsync(tall.X + tall.Width / 2, tall.Y + 4);
    await Said("one that stands goes up", double.Parse(await standing.Locator("input").InputValueAsync(), System.Globalization.CultureInfo.InvariantCulture) > 90);
}

async Task Hover(IPage page)
{
    await page.GotoAsync(url + "/docs/hover-card");
    var demo = Example(page, "hover-card-demo").First;
    var card = demo.Locator("[data-slot=hover-card-content]");
    await Said("no card is drawn before the pointer comes", !await card.IsVisibleAsync());
    await demo.Locator("[data-slot=hover-card-trigger]").HoverAsync();
    await card.WaitForAsync();
    await Shot(page, look + "-hover-card");
    await card.HoverAsync();
    await Task.Delay(400);
    await Said("the card stays under the pointer", await card.IsVisibleAsync());
    await page.Mouse.MoveAsync(2, 2);
    await page.Mouse.MoveAsync(4, 4);
    await card.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    await Said("and goes once it has left", true);
}

async Task ContextMenus(IPage page)
{
    await page.GotoAsync(url + "/docs/context-menu");
    var demo = Example(page, "context-menu-submenu");
    await demo.Locator("[data-slot=context-menu-trigger]").ScrollIntoViewIfNeededAsync();
    var area = (await demo.Locator("[data-slot=context-menu-trigger]").BoundingBoxAsync())!;
    await demo.Locator("[data-slot=context-menu-trigger]").ClickAsync(new() { Button = MouseButton.Right, Position = new() { X = 20, Y = 30 } });
    var menu = demo.Locator("[data-slot=context-menu-content]");
    await menu.WaitForAsync();
    // It comes in from the side by an animation, 8 px; its place is no transition's to move.
    await Said("the menu is opened where it stands, not moved there", await menu.EvaluateAsync<bool>("async e => { const all = e.getAnimations(); await Promise.all(all.map(a => a.finished)); return !all.some(a => a instanceof CSSTransition); }"));
    var scrolled = await page.EvaluateAsync<double>("() => scrollY");
    area = (await demo.Locator("[data-slot=context-menu-trigger]").BoundingBoxAsync())!;
    var at = (await menu.BoundingBoxAsync())!;
    await Said($"the menu is at the pointer: {at.X - area.X - 20:0.#}, {at.Y - area.Y - 30:0.#} off, the page scrolled {scrolled:0}", Math.Abs(at.X - area.X - 20) < 6 && Math.Abs(at.Y - area.Y - 30) < 8);
    await demo.GetByRole(AriaRole.Menuitem, new() { Name = "More Tools" }).HoverAsync();
    await demo.GetByRole(AriaRole.Menuitem, new() { Name = "Name Window..." }).WaitForAsync();
    await Shot(page, look + "-context-menu");
    await page.Keyboard.PressAsync("Escape");
    await page.Keyboard.PressAsync("Escape");
    await menu.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
}

async Task Menubars(IPage page)
{
    await page.GotoAsync(url + "/docs/menubar");
    var bar = Example(page, "menubar-demo").GetByRole(AriaRole.Menubar);
    var words = bar.Locator("[data-slot=menubar-trigger]");
    var open = bar.Locator("[data-slot=menubar-trigger][aria-expanded=true]");
    await words.First.ClickAsync();
    await Assert("the first menu opens", async () => await open.CountAsync() == 1 ? await open.InnerTextAsync() : null, "File");
    await Shot(page, look + "-menubar");
    await words.Nth(1).HoverAsync();
    await Assert("the pointer goes on to the next", async () => await open.CountAsync() == 1 ? await open.InnerTextAsync() : null, "Edit");
    await page.Keyboard.PressAsync("ArrowRight");
    await Assert("and so does the arrow", async () => await open.CountAsync() == 1 ? await open.InnerTextAsync() : null, "View");
    await page.Keyboard.PressAsync("Escape");
    await Assert("Escape shuts it", async () => (await open.CountAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture), "0");
    await page.Keyboard.PressAsync("ArrowLeft");
    await Assert("and the arrows walk the bar", () => page.EvaluateAsync<string?>("() => document.activeElement.textContent.trim()"), "Edit");
}

ILocator Example(IPage page, string name) => page.Locator($"[data-example='{name}']");

async Task Tabs(IPage page)
{
    await page.GotoAsync(url + "/docs/tabs");
    var example = Example(page, "tabs-demo");
    var tabs = example.GetByRole(AriaRole.Tab);
    await tabs.Nth(0).ClickAsync();
    await page.Keyboard.PressAsync("ArrowRight");
    await Assert("the arrow chooses the next tab", () => tabs.Nth(1).GetAttributeAsync("aria-selected"), "true");
    await Said("and its panel is the one shown", await example.GetByRole(AriaRole.Tabpanel).CountAsync() == 1);
    await Said("named by its tab", await example.GetByRole(AriaRole.Tabpanel, new() { Name = await tabs.Nth(1).InnerTextAsync() }).CountAsync() == 1);
    await Shot(page, look + "-tabs-second");
}

async Task Accordion(IPage page)
{
    await page.GotoAsync(url + "/docs/accordion");
    var items = Example(page, "accordion-demo").Locator("details");
    await Said("the first is open", await items.Nth(0).GetAttributeAsync("open") is not null);
    await items.Nth(1).Locator("summary").FocusAsync();
    await page.Keyboard.PressAsync("Enter");
    await Said("Enter opens the second", await items.Nth(1).GetAttributeAsync("open") is not null);
    await Said("and closes the first", await items.Nth(0).GetAttributeAsync("open") is null);
    var several = Example(page, "accordion-multiple").Locator("details");
    await several.Nth(0).Locator("summary").ClickAsync();
    await several.Nth(1).Locator("summary").ClickAsync();
    await Shot(page, look + "-accordion-second");
}

async Task Collapsible(IPage page)
{
    await page.GotoAsync(url + "/docs/collapsible");
    var example = Example(page, "collapsible-demo");
    var button = example.GetByRole(AriaRole.Button, new() { Name = "Toggle details" });
    await Said("closed, it says so", await button.GetAttributeAsync("aria-expanded") == "false" && !await example.GetByText("Shipping address").IsVisibleAsync());
    await button.FocusAsync();
    await page.Keyboard.PressAsync("Space");
    await example.GetByText("Shipping address").WaitForAsync();
    await Assert("open, it says so", () => button.GetAttributeAsync("aria-expanded"), "true");
}

async Task Tooltip(IPage page)
{
    await page.GotoAsync(url + "/docs/tooltip");
    var button = Example(page, "tooltip-demo").GetByRole(AriaRole.Button);
    await button.HoverAsync();
    var words = Example(page, "tooltip-demo").Locator("[data-slot=tooltip-content]");
    await words.WaitForAsync();
    await Said("it describes its button", await button.GetAttributeAsync("aria-describedby") == await words.GetAttributeAsync("id"));
    await Shot(page, look + "-tooltip");
    var (a, b) = (await button.BoundingBoxAsync(), await words.BoundingBoxAsync());
    await Said($"above it: {b!.Y + b.Height:0.#} over {a!.Y:0.#}, {(b.X + b.Width / 2) - (a.X + a.Width / 2):0.#} off the middle", b.Y + b.Height <= a.Y);
    await page.Keyboard.PressAsync("Escape");
    await words.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    foreach (var side in new[] { "Left", "Top", "Bottom", "Right" })
    {
        var sides = Example(page, "tooltip-sides");
        await sides.GetByRole(AriaRole.Button, new() { Name = side }).HoverAsync();
        await sides.Locator($"[data-slot=tooltip-content][data-side={side.ToLowerInvariant()}]").WaitForAsync();
        await Shot(page, $"{look}-tooltip-{side.ToLowerInvariant()}");
    }
}

async Task Menu(IPage page)
{
    await page.GotoAsync(url + "/docs/dropdown-menu");
    var example = Example(page, "dropdown-menu-submenu");
    await example.GetByRole(AriaRole.Button).FocusAsync();
    await page.Keyboard.PressAsync("Enter");
    var row = example.GetByRole(AriaRole.Menuitem, new() { Name = "Invite users" });
    await row.HoverAsync();
    await example.GetByRole(AriaRole.Menuitem, new() { Name = "Email" }).WaitForAsync();
    await Shot(page, look + "-submenu");
    var (a, b) = (await row.BoundingBoxAsync(), await example.Locator("[data-slot=dropdown-menu-sub-content]").First.BoundingBoxAsync());
    await Said($"the menu beside is beside: {b!.X:0.#} after {a!.X + a.Width:0.#}", b.X >= a.X + a.Width - 6);
    await page.Keyboard.PressAsync("Escape");
    await page.Keyboard.PressAsync("Escape");

    var boxes = Example(page, "dropdown-menu-checkboxes");
    await boxes.GetByRole(AriaRole.Button).ClickAsync();
    var panel = boxes.GetByRole(AriaRole.Menuitemcheckbox, new() { Name = "Panel" });
    await panel.ClickAsync();
    await Assert("a ticked row says so, and the menu stays", () => panel.GetAttributeAsync("aria-checked"), "true");
    await Said("a disabled row can't be ticked", await boxes.GetByRole(AriaRole.Menuitemcheckbox, new() { Name = "Activity Bar" }).GetAttributeAsync("aria-disabled") == "true");
    await Shot(page, look + "-menu-checkboxes");
    await page.Keyboard.PressAsync("Escape");
    var radios = Example(page, "dropdown-menu-radio-group");
    await radios.GetByRole(AriaRole.Button).ClickAsync();
    await radios.GetByRole(AriaRole.Menuitemradio, new() { Name = "Top" }).ClickAsync();
    await Assert("a chosen row says so", () => radios.GetByRole(AriaRole.Menuitemradio, new() { Name = "Top" }).GetAttributeAsync("aria-checked"), "true");
    await Assert("and the one before no longer", () => radios.GetByRole(AriaRole.Menuitemradio, new() { Name = "Bottom" }).GetAttributeAsync("aria-checked"), "false");
}

async Task Radio(IPage page)
{
    await page.GotoAsync(url + "/docs/radio-group");
    var radios = Example(page, "radio-group-demo").GetByRole(AriaRole.Radio);
    await Said("the default is chosen", await radios.Nth(1).IsCheckedAsync() || await radios.Nth(0).IsCheckedAsync());
    await radios.Nth(1).ClickAsync();
    await page.Keyboard.PressAsync("ArrowDown");
    await Said("the arrow chooses the next", await radios.Nth(2).IsCheckedAsync());
    await Said("a label names it", await Example(page, "radio-group-demo").GetByLabel("Compact").IsCheckedAsync());
    await Shot(page, look + "-radio");
}

async Task Dialogs(IPage page)
{
    await page.GotoAsync(url + "/docs/dialog");
    await Example(page, "dialog-demo").GetByRole(AriaRole.Button, new() { Name = "Open Dialog" }).ClickAsync();
    await page.GetByRole(AriaRole.Dialog, new() { Name = "Edit profile" }).WaitForAsync();
    await Shot(page, look + "-dialog");
    await page.Keyboard.PressAsync("Escape");
    await page.GotoAsync(url + "/docs/alert-dialog");
    await Example(page, "alert-dialog-media").GetByRole(AriaRole.Button).ClickAsync();
    await page.GetByRole(AriaRole.Alertdialog).WaitForAsync();
    await Shot(page, look + "-alert-dialog-media");
}

async Task Avatar(IPage page)
{
    await page.GotoAsync(url + "/docs/avatar");
    var picture = Example(page, "avatar-demo").Locator("[data-slot=avatar-image]");
    await Said("the picture stands", await picture.CountAsync() > 0);
    await picture.First.EvaluateAsync("i => { i.src = '/img/none.svg'; }");
    await Example(page, "avatar-demo").Locator("[data-slot=avatar]").First.Locator("[data-slot=avatar-image]").WaitForAsync(new() { State = WaitForSelectorState.Detached });
    await Said("one that can't be loaded gives way to its letters", await Example(page, "avatar-demo").Locator("[data-slot=avatar-fallback]").First.IsVisibleAsync());
}

// Waits for what a press answers over the wire.
async Task Assert(string what, Func<Task<string?>> read, string wanted)
{
    var until = DateTime.UtcNow.AddSeconds(5);
    while (await read() != wanted && DateTime.UtcNow < until)
    {
        await Task.Delay(50);
    }

    await Said(what, await read() == wanted);
}

Task Said(string what, bool holds)
{
    Console.WriteLine($"RESULT {look} {(holds ? "holds" : "FAILS")}: {what}");
    failed += holds ? 0 : 1;
    return Task.CompletedTask;
}

async Task Try(string name, IPage page, Func<Task> steps)
{
    if (!only.IsMatch(name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..]))
    {
        return;
    }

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
