#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// What the kit's larger parts do in a browser, and their pictures, over the running sample.
//   dotnet run scripts/shadcn/journeys.cs -- <url> <nova | vega> <out dir> [only this one]
using System.Text.RegularExpressions;
using Microsoft.Playwright;

var (url, look, folder) = (args[0], args[1], Directory.CreateDirectory(args[2]).FullName);
using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var failed = 0;

foreach (var (name, journey) in new (string, Func<Task>)[] { ("sidebar", Sidebar), ("sidebar-phone", SidebarOnAPhone), ("sidebar-moves", SidebarOverPages), ("table", DataTables), ("resizable", Resizable), ("toast", Toasts), ("toast-swipe", ToastSwiped) })
{
    if (args.Length > 3 && args[3] != name)
    {
        continue;
    }

    try
    {
        await journey();
        Console.WriteLine($"RESULT {look}-{name} ok");
    }
    catch (Exception why) when (why is PlaywrightException or TimeoutException or InvalidOperationException)
    {
        failed++;
        Console.WriteLine($"RESULT {look}-{name} FAILS: {string.Join(" | ", why.Message.Split('\n').Take(6))}");
        foreach (var (page, at) in browser.Contexts.SelectMany(static c => c.Pages).Select(static (p, i) => (p, i)))
        {
            await page.ScreenshotAsync(new() { Path = $"{folder}/{look}-{name}-failed-{at}.png" });
        }
    }

    foreach (var context in browser.Contexts.ToArray())
    {
        await context.CloseAsync();
    }
}

return failed;

async Task Resizable()
{
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/view/resizable-demo");
    await Live(page);
    const string Wide = "document.querySelector('[data-slot=resizable-panel]').getBoundingClientRect().width / document.querySelector('[data-slot=resizable-panel-group]').getBoundingClientRect().width";
    var line = page.Locator("[data-slot=resizable-handle][aria-orientation=vertical]").First;
    await Until(page, "the panels begin as the page says", $"() => Math.abs({Wide} - 0.5) < 0.01");
    await Until(page, "the line says where it stands", "() => document.querySelector('[data-slot=resizable-handle]').getAttribute('aria-valuenow') === '50'");
    await Shot(page, "resizable");

    var box = (await line.BoundingBoxAsync())!;
    await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + 40);
    await page.Mouse.DownAsync();
    await page.Mouse.MoveAsync(box.X - 60, box.Y + 40, new() { Steps = 5 });
    await page.Mouse.UpAsync();
    await Until(page, "the pointer moves it", $"() => {Wide} < 0.4 && {Wide} > 0.25");

    await line.FocusAsync();
    var before = await page.EvaluateAsync<double>("() => " + Wide);
    await page.Keyboard.PressAsync("ArrowRight");
    await Until(page, "an arrow moves it by five hundredths", FormattableString.Invariant($"() => Math.abs({Wide} - {before} - 0.05) < 0.01"));
    await page.Keyboard.PressAsync("Home");
    await Until(page, "Home closes the first", $"() => {Wide} < 0.01");
    await page.Keyboard.PressAsync("End");
    await Until(page, "End gives it all there is", $"() => {Wide} > 0.98");

    // The group inside stands the other way, and its line is its own.
    var lies = page.Locator("[data-slot=resizable-handle][aria-orientation=horizontal]");
    await page.Keyboard.PressAsync("Home");
    await lies.FocusAsync();
    await page.Keyboard.PressAsync("ArrowDown");
    await Until(page, "the one inside moves down", "() => document.querySelector('[data-slot=resizable-handle][aria-orientation=horizontal]').getAttribute('aria-valuenow') === '30'");
}

async Task Sidebar()
{
    foreach (var dark in new[] { true, false })
    {
        var page = await Open(1280, dark);
        await page.GotoAsync(url + "/view/sidebar-demo");
        await Live(page);
        await Shot(page, "sidebar" + (dark ? "-dark" : ""));
        await page.GetByRole(AriaRole.Button, new() { Name = "Acme Inc" }).ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { NameRegex = new Regex("Acme Corp") }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Acme Corp." }).WaitForAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Models" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Genesis" }).WaitForAsync();

        await page.Locator("[data-slot=sidebar-trigger]").ClickAsync();
        await Until(page, "it is as wide as its icons", "() => document.querySelector('[data-slot=sidebar-container]').getBoundingClientRect().width === 48");
        await Until(page, "the page has the rest", "() => document.querySelector('[data-slot=sidebar-inset]').getBoundingClientRect().left === 48");
        await page.GetByRole(AriaRole.Button, new() { Name = "Models" }).HoverAsync();
        await Until(page, "a row says its words beside its icon", "() => [...document.querySelectorAll('[data-slot=tooltip-content]')].filter(t => t.matches(':popover-open') && getComputedStyle(t).display !== 'none').map(t => t.dataset.words).join() === 'Models'");
        await Shot(page, "sidebar-icons" + (dark ? "-dark" : ""));

        // Remembered: the next page is drawn narrow from its first byte.
        await Until(page, "the page was told", "() => !document.documentElement.hasAttribute('data-rask-busy')");
        var html = await (await page.APIRequest.GetAsync(url + "/view/sidebar-demo")).TextAsync();
        Holds("the first byte says it is collapsed", html.Contains("data-state=\"collapsed\"", StringComparison.Ordinal));
        await page.ReloadAsync();
        await Live(page);
        await Until(page, "it is still narrow", "() => document.querySelector('[data-slot=sidebar-container]').getBoundingClientRect().width === 48");

        await page.Keyboard.PressAsync("Control+b");
        await Until(page, "the keys open it", "() => document.querySelector('[data-slot=sidebar-container]').getBoundingClientRect().width === 256");
        // Quicker than the answers: what the reader said last stands.
        for (var press = 0; press < 5; press++)
        {
            await page.Keyboard.PressAsync("Control+b");
        }

        await Quiet(page);
        Holds("five presses close it", await page.EvaluateAsync<string>("() => document.querySelector('[data-slot=sidebar]').dataset.state") == "collapsed");
        await page.Locator("[data-sidebar=rail]").ClickAsync(new() { Position = new() { X = 12, Y = 400 } });
        await Until(page, "its edge opens it", "() => document.querySelector('[data-slot=sidebar]').dataset.state === 'expanded'");
    }
}

// Three behind each other, opened out under the pointer; each goes by its cross, its button, its time, a finger.
async Task Toasts()
{
    const string Look = "() => [...document.querySelectorAll('[data-slot=toast]:not([data-rask-managed])')].filter(t => t.style.display !== 'none').map(t => { const b = t.getBoundingClientRect(); return { top: Math.round(b.top), height: Math.round(b.height), bottom: Math.round(b.bottom), width: Math.round(b.width) }; })";
    foreach (var dark in new[] { false, true })
    {
        var page = await Open(1280, dark);
        await page.GotoAsync(url + "/view/toast-types");
        await Live(page);
        await page.EvaluateAsync("() => dispatchEvent(new Event('blur'))"); // a window left alone holds their time: what is looked at stays
        foreach (var kind in new[] { "Default", "Success", "Info", "Warning" })
        {
            await page.GetByRole(AriaRole.Button, new() { Name = kind, Exact = true }).ClickAsync();
        }

        await Until(page, "four are there", "() => document.querySelectorAll('[data-slot=toast]:not([data-rask-managed])').length === 4");
        await Until(page, "they came to rest", "() => document.querySelectorAll('[data-slot=toast]').length === 4 && [...document.querySelectorAll('[data-slot=toast]')].every(t => t.getAnimations().length === 0)");
        await Shot(page, "toast-stack" + (dark ? "-dark" : ""));
        await Until(page, "the fourth is not seen", "() => { const all = [...document.querySelectorAll('[data-slot=toast]')]; return all[3].inert && getComputedStyle(all[3]).opacity === '0' && all.slice(0, 3).every(t => !t.inert && getComputedStyle(t).opacity === '1'); }");
        await Until(page, "each is 12 px over the one in front of it, and a tenth smaller", $"() => {{ const t = ({Look})(); return t[0].top - t[1].top === 12 && t[1].top - t[2].top === 12 && Math.abs(t[1].width - t[0].width * 0.9) <= 1; }}");
        await page.Locator("[data-slot=toast]").First.HoverAsync();
        await Until(page, "they open out, 12 px between them", $"() => {{ const t = ({Look})(); return t[0].top - t[1].bottom === 12 && t[1].top - t[2].bottom === 12 && t[0].width === t[2].width; }}");
        await Shot(page, "toast-open" + (dark ? "-dark" : ""));
        await page.EvaluateAsync("() => dispatchEvent(new Event('focus'))");
        await page.WaitForTimeoutAsync(6000);
        Holds("under the pointer none goes", await page.Locator("[data-slot=toast]").CountAsync() == 4);
        await page.Locator("[data-slot=toast]").First.GetByRole(AriaRole.Button, new() { Name = "Close toast" }).ClickAsync();
        await Until(page, "one is seen to go", "() => document.querySelector('[data-slot=toast][data-rask-managed][data-ending-style]') !== null");
        await Until(page, "and is gone, and the fourth is seen", "() => { const all = [...document.querySelectorAll('[data-slot=toast]')]; return all.length === 3 && all.every(t => !t.inert); }");
        await page.EvaluateAsync("() => dispatchEvent(new Event('blur'))");
        await page.Mouse.MoveAsync(20, 20);
        await Until(page, "they close behind each other", $"() => {{ const t = ({Look})(); return t[0].top - t[1].top === 12; }}");
        await page.EvaluateAsync("() => dispatchEvent(new Event('focus'))");
        await page.WaitForFunctionAsync("() => document.querySelectorAll('[data-slot=toast]').length === 0", null, new() { Timeout = 15000 });
        await Until(page, "with none, nothing stands over the page", "() => !document.querySelector('[data-slot=toast-viewport]').matches(':popover-open')");

        await page.GetByRole(AriaRole.Button, new() { Name = "Error" }).ClickAsync();
        await Until(page, "what went wrong is said at once", "() => document.querySelector('[role=alert]')?.textContent.trim() === 'The event could not be created.'");
        await page.Keyboard.PressAsync("F6");
        await Until(page, "F6 goes to the toasts", "() => document.activeElement.dataset.slot === 'toast-viewport' && document.querySelector('[data-slot=toast]').hasAttribute('data-expanded')");
        await page.Keyboard.PressAsync("Tab");
        await Until(page, "Tab to the toast", "() => document.activeElement.dataset.slot === 'toast' && !document.activeElement.hasAttribute('aria-hidden')");
        await page.Keyboard.PressAsync("Escape");
        await Until(page, "Escape puts it away, and the focus is back", "() => !document.querySelector('[data-slot=toast]') && document.activeElement.textContent === 'Error'");

        await page.GotoAsync(url + "/view/toast-demo");
        await Live(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Show Toast" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Event created" }).WaitForAsync();
        await Until(page, "it came to rest", "() => document.querySelector('[data-slot=toast]').getAnimations().length === 0");
        await Shot(page, "toast" + (dark ? "-dark" : ""));
        await page.GetByRole(AriaRole.Button, new() { Name = "Undo" }).ClickAsync();
        await Until(page, "its button puts it away", "() => !document.querySelector('[data-slot=toast]')");

        await page.GotoAsync(url + "/view/toast-promise");
        await Live(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Create Event" }).ClickAsync();
        await page.GetByText("Creating event…").WaitForAsync();
        Holds("work going on turns", await page.EvaluateAsync<bool>("() => document.querySelector('[data-slot=toast-icon] svg').getAnimations().length === 1"));
        await page.GetByText("Event created.").WaitForAsync();
        Holds("one toast says both", await page.Locator("[data-slot=toast]").CountAsync() == 1);
        await page.WaitForFunctionAsync("() => !document.querySelector('[data-slot=toast]')", null, new() { Timeout = 8000 });
        await page.CloseAsync();
    }
}

async Task ToastSwiped()
{
    var page = await Open(390, false);
    await page.GotoAsync(url + "/view/toast-types");
    await Live(page);
    foreach (var (name, x, y, goes) in new[] { ("a little to the right", 25, 0, false), ("to the left", -120, 0, false), ("up", 0, -90, false), ("to the right", 90, 0, true), ("down", 0, 60, true) })
    {
        if (await page.Locator("[data-slot=toast]").CountAsync() == 0)
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Info" }).ClickAsync();
        }

        await Until(page, "it stands", "() => { const t = document.querySelector('[data-slot=toast]'); return t && t.getAnimations().length === 0; }");
        var box = (await page.Locator("[data-slot=toast]").BoundingBoxAsync())!;
        Holds("a phone's margin on both sides", box.X == 16 && box.Width == 358);
        var (fromX, fromY) = (box.X + 40, box.Y + 12);
        await page.Mouse.MoveAsync(fromX, fromY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(fromX, fromY);
        await page.Mouse.MoveAsync(fromX + (x / 2f), fromY + (y / 2f), new() { Steps = 4 });
        await page.Mouse.MoveAsync(fromX + x, fromY + y, new() { Steps = 4 });
        if (goes)
        {
            await Until(page, "it follows the finger", $"() => {{ const b = document.querySelector('[data-slot=toast]').getBoundingClientRect(); return Math.abs(b.x - {box.X + x}) < 1 && Math.abs(b.y - {box.Y + y}) < 1; }}");
        }

        await page.Mouse.UpAsync();
        if (goes)
        {
            await Until(page, $"swiped {name} it goes that way", "() => { const t = document.querySelector('[data-rask-managed][data-slot=toast]'); return !t || t.hasAttribute('data-swipe-direction'); }");
            await Until(page, "and is gone", "() => !document.querySelector('[data-slot=toast]')");
        }
        else
        {
            await Until(page, $"swiped {name} it comes back", $"() => {{ const t = document.querySelector('[data-slot=toast]:not([data-rask-managed])'), b = t.getBoundingClientRect(); return b.x === {box.X} && Math.abs(b.y - {box.Y}) < 1 && !t.hasAttribute('data-swipe-direction'); }}");
        }

        await page.Mouse.MoveAsync(20, 20);
    }
}

async Task SidebarOnAPhone()
{
    var page = await Open(390, false);
    await page.GotoAsync(url + "/view/sidebar-demo");
    await Live(page);
    var trigger = page.Locator("[data-slot=sidebar-trigger]");
    var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Sidebar" });
    Holds("it is not seen", await page.GetByText("Playground").IsVisibleAsync() is false);
    await Shot(page, "sidebar-phone-shut");
    await trigger.ClickAsync();
    await sheet.WaitForAsync();
    await Until(page, "it came in", "() => { const b = document.querySelector('[data-slot=sidebar-container]').getBoundingClientRect(); return b.left === 0 && b.width === 288 && b.height === innerHeight; }");
    await Until(page, "the focus is in it", "() => document.querySelector('[data-slot=sidebar-container]').contains(document.activeElement)");
    Holds("the page behind it is out of reach", await page.EvaluateAsync<bool>("() => document.querySelector('[data-slot=sidebar-inset]').inert"));
    await Shot(page, "sidebar-phone");
    await page.Keyboard.PressAsync("Escape");
    await sheet.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    await Until(page, "the focus is back", "() => document.activeElement === document.querySelector('[data-slot=sidebar-trigger]')");
    Holds("the page can be used", await page.EvaluateAsync<bool>("() => !document.querySelector('[data-slot=sidebar-inset]').inert && !document.querySelector('[inert]')"));
    await trigger.ClickAsync();
    await sheet.WaitForAsync();
    await page.Mouse.ClickAsync(370, 500);
    await sheet.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
}

async Task DataTables()
{
    foreach (var dark in new[] { true, false })
    {
        var name = dark ? "-dark" : "";
        var page = await Open(1280, dark);
        await page.GotoAsync(url + "/payments/few");
        await Live(page);
        await page.GetByRole(AriaRole.Checkbox, new() { Name = "Select row" }).Nth(1).ClickAsync();
        await page.GetByText("1 of 5 row(s) selected.").WaitForAsync();
        await Until(page, "the box over them is half ticked", "() => document.querySelector('thead input[type=checkbox]').indeterminate");
        await page.GetByRole(AriaRole.Button, new() { Name = "Email" }).ClickAsync();
        await Until(page, "sorted as people do", "() => document.querySelector('tbody tr').innerText.toLowerCase().includes('abe45')");
        await Shot(page, "table" + name);
        await page.GetByRole(AriaRole.Button, new() { Name = "View" }).ClickAsync();
        await page.GetByRole(AriaRole.Menuitemcheckbox, new() { Name = "Status" }).WaitForAsync();
        await Shot(page, "table-columns" + name);
        await page.GetByRole(AriaRole.Menuitemcheckbox, new() { Name = "Status" }).ClickAsync();
        await page.GetByRole(AriaRole.Columnheader, new() { Name = "Status" }).WaitForAsync(new() { State = WaitForSelectorState.Detached });
        await page.Keyboard.PressAsync("Escape");
        await page.GetByPlaceholder("Filter emails...").FillAsync("silas");
        await Until(page, "one row is left", "() => document.querySelectorAll('tbody tr').length === 1");
    }

    var list = await Open(1280, false);
    await list.GotoAsync(url + "/payments");
    await Live(list);
    await list.GetByRole(AriaRole.Link, new() { Name = "Go to next page" }).ClickAsync();
    await list.GetByText("Page 2 of 100").WaitForAsync();
    await Shot(list, "table-pages");
    await list.GetByRole(AriaRole.Button, new() { Name = "Amount" }).FocusAsync();
    await list.Keyboard.PressAsync("Enter");
    await list.GetByText("Page 1 of 100").WaitForAsync();
    await list.Keyboard.PressAsync("Enter");
    await Until(list, "the keys turned it round", "() => document.querySelector('th[aria-sort=descending]')?.innerText.includes('Amount')");
    Holds("the address says it", new Uri(list.Url).Query == "?sort=amount&dir=descending");
    await list.GetByLabel("Rows per page").ClickAsync();
    await list.GetByRole(AriaRole.Option, new() { Name = "50", Exact = true }).ClickAsync();
    await Until(list, "fifty rows", "() => document.querySelectorAll('tbody tr').length === 50");
    await list.GoBackAsync();
    await Until(list, "back is ten rows", "() => document.querySelectorAll('tbody tr').length === 10");

    await list.GetByRole(AriaRole.Button, new() { Name = "Show details" }).First.ClickAsync();
    await list.GetByText("on the first try.").WaitForAsync();
    await Shot(list, "table-unfolded");

    var phone = await Open(390, false);
    await phone.GotoAsync(url + "/payments");
    await Live(phone);
    Holds("the page does not scroll sideways", await phone.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"));
    await Shot(phone, "table-phone");
}

// Out of the layout and back, twice, with no page load: one press is still one turn, and a row is lit where it leads.
async Task SidebarOverPages()
{
    const string State = "document.querySelector('[data-slot=sidebar]').dataset.state";
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/menu/in");
    await Live(page);
    await page.EvaluateAsync("() => { window.samePage = true; }");
    for (var round = 0; round < 2; round++)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "Going out" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new() { Name = "Going out" }).WaitForAsync();
        await Until(page, "the row of the page is lit", "() => [...document.querySelectorAll('[data-sidebar=menu-button][data-active]')].map(r => r.textContent.trim()).join() === 'Going out'");
        await page.GetByRole(AriaRole.Link, new() { Name = "Start" }).ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { Name = "Menu" }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new() { Name = "Coming in" }).WaitForAsync();
        await Quiet(page);
    }

    // Off the row just pressed: the words of a narrow sidebar's row come beside it, over the button that opens it again.
    await page.Mouse.MoveAsync(640, 500);
    Holds("it is the same page all along", await page.EvaluateAsync<bool>("() => window.samePage === true"));
    foreach (var state in new[] { "collapsed", "expanded" })
    {
        await page.Keyboard.PressAsync("Control+b");
        await Quiet(page);
        Holds("one press of the keys is one turn, to " + state, await page.EvaluateAsync<string>("() => " + State) == state);
        await page.Locator("[data-slot=sidebar-trigger]").ClickAsync();
        await Quiet(page);
        Holds("one press of the button is one turn", await page.EvaluateAsync<string>("() => " + State) != state);
        await page.Locator("[data-slot=sidebar-trigger]").ClickAsync();
        await Quiet(page);
    }

    var phone = await Open(390, false);
    await phone.GotoAsync(url + "/menu/in");
    await Live(phone);
    await phone.Locator("[data-slot=sidebar-trigger]").ClickAsync();
    await phone.GetByRole(AriaRole.Dialog, new() { Name = "Sidebar" }).GetByRole(AriaRole.Link, new() { Name = "Going out" }).ClickAsync();
    await phone.GetByRole(AriaRole.Heading, new() { Name = "Going out" }).WaitForAsync();
    await phone.GetByRole(AriaRole.Dialog, new() { Name = "Sidebar" }).WaitForAsync(new() { State = WaitForSelectorState.Hidden });
    Holds("the page can be used after the move", await phone.EvaluateAsync<bool>("() => !document.querySelector('[inert]')"));
}

async Task Live(IPage page)
{
    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    await Quiet(page);
}

Task Quiet(IPage page) => Until(page, "the page is at rest", "() => !document.documentElement.hasAttribute('data-rask-busy') && !document.body.hasAttribute('data-rask-busy')");

async Task Until(IPage page, string what, string holds)
{
    try
    {
        await page.WaitForFunctionAsync(holds);
    }
    catch (TimeoutException)
    {
        throw new InvalidOperationException("not so: " + what);
    }
}

static void Holds(string what, bool so)
{
    if (!so)
    {
        throw new InvalidOperationException("not so: " + what);
    }
}

async Task<IPage> Open(int width, bool dark)
{
    var context = await browser.NewContextAsync(new() { Locale = "en-GB", ViewportSize = new() { Width = width, Height = width == 390 ? 844 : 900 }, DeviceScaleFactor = width == 390 ? 2 : 1, ReducedMotion = ReducedMotion.Reduce });
    context.SetDefaultTimeout(8000);
    if (dark)
    {
        await context.AddInitScriptAsync("const d = () => { const h = document.documentElement; if (h && !h.classList.contains('dark')) h.classList.add('dark'); }; d(); new MutationObserver(d).observe(document, {childList: true, subtree: true, attributes: true, attributeFilter: ['class']});");
    }

    var page = await context.NewPageAsync();
    page.PageError += (_, error) => { failed++; Console.WriteLine("RESULT a script fails: " + error); };
    return page;
}

async Task Shot(IPage page, string name)
{
    await page.WaitForTimeoutAsync(350);
    await page.ScreenshotAsync(new() { Path = $"{folder}/{look}-{name}.png" });
}
