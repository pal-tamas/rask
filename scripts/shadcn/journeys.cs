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

foreach (var (name, journey) in new (string, Func<Task>)[] { ("sidebar", Sidebar), ("sidebar-phone", SidebarOnAPhone), ("sidebar-moves", SidebarOverPages), ("table", DataTables), ("resizable", Resizable), ("carousel", Carousels), ("toast", Toasts), ("toast-swipe", ToastSwiped), ("drawer", Drawers), ("navigation", Navigation), ("toast-dialog", ToastsOverADialog), ("code-block", CodeBlocks), ("trace", Traces), ("questionnaire", Questions), ("chart", Charts), ("messages", Messages), ("phone", EveryExampleOnAPhone) })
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
        Console.WriteLine($"RESULT {look}-{name} FAILS: {string.Join(" | ", why.Message.Split('\n').Take(40))}");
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

async Task CodeBlocks()
{
    var page = await Open(1280, false);
    await page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
    await page.GotoAsync(url + "/view/code-block-demo");
    await Live(page);
    await Shot(page, "code-block");
    var copy = page.Locator("[data-slot=code-block-copy-button]");
    await Until(page, "it shows the two sheets of paper", "() => getComputedStyle(document.querySelector('.ui-when-copied')).display === 'none' && getComputedStyle(document.querySelector('.ui-unless-copied')).display !== 'none'");
    await copy.ClickAsync();
    await Until(page, "the tick, its name and what a screen reader is told say it copied", "() => { const b = document.querySelector('[data-slot=code-block-copy-button]'); return b.getAttribute('aria-label') === 'Copied' && getComputedStyle(b.querySelector('.ui-when-copied')).display !== 'none' && document.querySelector('.rask-route-announcer').textContent === 'Copied'; }");
    await Until(page, "through the one live region the page has", "() => document.querySelectorAll('.rask-route-announcer').length === 1");
    await Until(page, "the whole code was copied, without its numbers", "async () => { const t = await navigator.clipboard.readText(); return t.startsWith('import { streamText }') && t.trimEnd().endsWith('}') && t.split('\\n').length === 13; }");
    await copy.ClickAsync(); // a second press while it still says so
    await Until(page, "it is a button that copies again", "() => { const b = document.querySelector('[data-slot=code-block-copy-button]'); return b.getAttribute('aria-label') === 'Copy' && !b.hasAttribute('data-copied') && !b.hasAttribute('data-copied-from'); }");
    var wrap = page.GetByRole(AriaRole.Button, new() { Name = "Wrap lines" });
    await wrap.ClickAsync();
    await Until(page, "the lines wrap", "() => { const p = document.querySelector('pre'); return p.dataset.wrap === 'true' && getComputedStyle(p).whiteSpace.startsWith('pre-wrap') && p.scrollWidth <= p.clientWidth; }");
    var saved = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Button, new() { Name = "Download" }).ClickAsync());
    if (saved.SuggestedFilename != "route.ts")
    {
        throw new InvalidOperationException($"the file is called {saved.SuggestedFilename}");
    }

    foreach (var name in new[] { "ansi", "diff", "streaming", "tabs", "show-more", "destructive", "floating-actions" })
    {
        await page.GotoAsync($"{url}/view/code-block-{name}");
        await Live(page);
        await Shot(page, "code-block-" + name);
    }
}

async Task Questions()
{
    const string Shown = "[...document.querySelectorAll('fieldset')].filter(f => !f.hidden && !f.inert).map(f => f.querySelector('[data-slot=questionnaire-title]').textContent).join()";
    const string Buttons = "[...document.querySelectorAll('[data-slot=questionnaire-actions] button')].filter(b => !b.hidden).map(b => b.textContent.trim()).join()";
    const string Line = "document.querySelector('[role=progressbar]').textContent.trim()";
    const string Focus = "document.activeElement";
    var page = await Open(1280, false);
    // On the words, where the choice's own box lies over them and takes the click, as it does a person's.
    Task Press(string words) => page.GetByText(words).ClickAsync(new() { Force = true });
    await page.GotoAsync(url + "/view/questionnaire-demo");
    Holds("the first drawing has the first question", await page.EvaluateAsync<bool>($"() => {Shown} === 'What should the agent build next?' && {Line} === 'Question 1 of 3' && {Buttons} === 'Next'"));
    await Live(page);
    await Until(page, "each answer has its key", "() => [...document.querySelectorAll('fieldset:not([hidden]) [data-slot=questionnaire-choice-shortcut]')].map(k => k.textContent).join('') === 'ABC' && document.querySelector('fieldset').dataset.status === 'unanswered'");
    await Shot(page, "questionnaire");
    await page.GetByRole(AriaRole.Button, new() { Name = "Next" }).ClickAsync();
    await Until(page, "it asks for an answer, and is at the first", $"() => {Shown}.startsWith('What should the agent') && !document.querySelector('[data-slot=questionnaire-error]').hidden && {Focus}.value === 'tool-calls'");
    await page.Keyboard.PressAsync("b");
    await Until(page, "a key chooses", $"() => {Focus}.value === 'approvals' && {Focus}.checked && document.querySelector('[data-slot=questionnaire-error]').hidden");
    await page.Keyboard.PressAsync("Enter");
    await Until(page, "Enter goes on", $"() => {Shown}.startsWith('What should every') && {Line} === 'Question 2 of 3' && {Buttons} === 'Previous,Skip,Next' && {Focus}.tagName === 'FIELDSET'");
    await Press("Decisions");
    await Press("Risks");
    await page.GetByRole(AriaRole.Button, new() { Name = "Previous" }).ClickAsync();
    await Until(page, "and back", $"() => {Line} === 'Question 1 of 3'");
    await page.GetByPlaceholder("Describe another feature…").FillAsync("Memory");
    await Until(page, "own words take the place of the answer chosen", "() => !document.querySelector('input[value=approvals]').checked");
    await page.Keyboard.PressAsync("Control+Enter");
    await Until(page, "what was chosen there is kept", $"() => {Line} === 'Question 2 of 3' && [...document.querySelectorAll('fieldset:not([hidden]) input:checked')].map(i => i.value).join() === 'decisions,risks'");
    await page.Keyboard.PressAsync("ArrowRight");
    await Until(page, "the arrows go too, and the last one can be sent", $"() => {Line} === 'Question 3 of 3' && {Buttons} === 'Previous,Save plan'");
    await Press("Start now");
    await page.GetByRole(AriaRole.Button, new() { Name = "Save plan" }).ClickAsync();
    await Until(page, "the page is handed the answers", "() => document.body.textContent.includes('Direction: Memory · Progress signals: decisions, risks · Timing: now')");

    await page.GotoAsync(url + "/view/questionnaire-conditional");
    await Live(page);
    await Press("Cloud workspace");
    await Until(page, "an answer brings a question in", $"() => {Line} === 'Question 1 of 3'");
    await page.GetByRole(AriaRole.Button, new() { Name = "Next" }).ClickAsync();
    await Until(page, "which comes next", $"() => {Shown} === 'Which cloud environment should it use?'");

    await page.GotoAsync(url + "/view/questionnaire-validation");
    await Live(page);
    await Press("Concise summary");
    await page.GetByRole(AriaRole.Button, new() { Name = "Next" }).ClickAsync();
    await Until(page, "the page draws the line itself", "() => document.querySelector('fieldset:not([hidden]) [role=progressbar]').textContent.trim() === '2 / 2'");
    await Press("Public audience");
    await page.GetByRole(AriaRole.Button, new() { Name = "Validate answers" }).ClickAsync();
    await Until(page, "what the page refuses is shown at its question", $"() => {Shown}.startsWith('How much detail') && document.querySelector('[role=alert]').textContent.startsWith('Public answers need')");

    await page.GotoAsync(url + "/view/questionnaire-resume");
    await Live(page);
    await Until(page, "saved answers are there", $"() => {Line} === 'Question 2 of 3' && document.querySelectorAll('fieldset:not([hidden]) input:checked').length === 2");
    await Press("Run the typecheck");
    await page.GetByRole(AriaRole.Button, new() { Name = "Next" }).ClickAsync();
    await page.GetByRole(AriaRole.Button, new() { Name = "Reset changes" }).ClickAsync();
    await Until(page, "and are put back", $"() => {Line} === 'Question 2 of 3' && document.querySelectorAll('fieldset:not([hidden]) input:checked').length === 2");
}

async Task Messages()
{
    const string View = "document.querySelector('[data-slot=message-scroller-viewport]')";
    const string Button = "document.querySelector('[data-slot=message-scroller-button]')";
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/view/message-scroller-opening-position");
    await Live(page);
    const string Anchor = "(() => { const v = " + View + ", a = document.querySelector('[data-message-id=open-3]'); return a.getBoundingClientRect().top - v.getBoundingClientRect().top; })()";
    await Until(page, "it opens, seen, with the last turn at its top and the one before looking in", $"() => !{View}.hasAttribute('data-pending-scroll') && {Anchor} > 40 && {Anchor} < 110 && {View}.scrollTop > 0");
    await Shot(page, "messages");
    await Until(page, "there is more below: the button is there", $"() => {Button}.dataset.active === 'true' && !{Button}.inert && {View}.dataset.scrollable === 'start end'");
    await page.Locator("[data-slot=message-scroller-button]").ClickAsync();
    await Until(page, "it goes to the end, and is gone there", $"() => {{ const v = {View}; return Math.abs(v.scrollHeight - v.clientHeight - v.scrollTop) < 2 && {Button}.dataset.active === 'false' && {Button}.inert; }}");
    await page.GetByRole(AriaRole.Tab, new() { Name = "start" }).ClickAsync();
    await Until(page, "the page sends it to the start", $"() => {View}.scrollTop === 0 && {Button}.dataset.active === 'true'");
    await page.GetByRole(AriaRole.Tab, new() { Name = "last-anchor" }).ClickAsync();
    await Until(page, "and to a message", $"() => {Anchor} > 40 && {Anchor} < 110");

    await page.GotoAsync(url + "/view/message-scroller-scrollable");
    await Live(page);
    await Until(page, "it opens at the start, and the page knows", $"() => {View}.scrollTop === 0 && document.body.textContent.includes('You can only scroll down.')");
    await page.EvaluateAsync($"() => {{ {View}.scrollTop = 300; }}");
    await Until(page, "in the middle", "() => document.body.textContent.includes('You can scroll both ways.')");
    await page.EvaluateAsync($"() => {{ {View}.scrollTop = 1e6; }}");
    await Until(page, "at the end", "() => document.body.textContent.includes('You can only scroll up.')");
}

async Task Traces()
{
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/view/trace-collapsible");
    await Live(page);
    await Shot(page, "trace");
    // Whatever it is at first, a press turns it, and it glides: some height between nothing and all of it is seen on the way.
    const string Watch = "() => { const c = document.querySelector('[data-slot=trace-collapsible-content]'), all = window.seen = []; const f = () => { all.push(c.hidden ? 0 : c.offsetHeight); if (all.length < 60) requestAnimationFrame(f); else window.rests = true; }; window.rests = false; f(); }";
    var button = page.Locator("[data-slot=trace-collapsible-trigger]").First;
    for (var i = 0; i < 2; i++)
    {
        var open = await button.GetAttributeAsync("aria-expanded") == "true";
        await page.EvaluateAsync(Watch);
        await button.ClickAsync();
        await Until(page, $"it glides {(open ? "shut" : "open")}", $"() => {{ const c = document.querySelector('[data-slot=trace-collapsible-content]'), full = Math.max(...window.seen); return window.rests && window.seen.some(h => h > 0 && h < full) && c.hidden === {(open ? "true" : "false")} && !c.hasAttribute('data-ending-style') && !c.style.getPropertyValue('--collapsible-panel-height'); }}");
    }

    await page.GotoAsync(url + "/view/trace-demo");
    await Live(page);
    await Shot(page, "trace-demo");
    await page.GetByRole(AriaRole.Button, new() { Name = "Replay" }).ClickAsync();
    await Until(page, "it thinks", "() => document.querySelector('[data-status=running]')?.textContent.includes('Thinking')");
    await Until(page, "and has its answer", "() => document.body.textContent.includes('commit the lockfile.') && document.querySelectorAll('[data-status=error]').length === 1");
}

async Task Charts()
{
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/view/chart-example-legend");
    await Live(page);
    const string Shown = "[...document.querySelectorAll('[data-rask-chart-tip]:not([hidden])')].map(t => t.textContent).join()";
    const string Tips = "getComputedStyle(document.querySelector('[data-rask-chart-tips]')).visibility";
    await Until(page, "it is drawn for the box it has", "() => { const svg = document.querySelector('svg.recharts-surface'), box = svg.getBoundingClientRect(); return Math.abs(svg.viewBox.baseVal.width - box.width) < 1 && Math.abs(svg.viewBox.baseVal.height - box.height) < 1; }");
    await Shot(page, "chart");
    var plot = (await page.Locator("svg.recharts-surface").BoundingBoxAsync())!;
    await page.Mouse.MoveAsync(plot.X + (plot.Width * 0.25f), plot.Y + (plot.Height * 0.4f));
    await Until(page, "the pointer shows its row's tooltip", $"() => {Tips} === 'visible' && {Shown} === 'FebruaryDesktop305Mobile200'");
    await Until(page, "and the row is marked", "() => document.querySelector('[data-rask-chart-part=cursor]').getAttribute('visibility') === 'visible'");
    await Shot(page, "chart-tooltip");
    await page.Mouse.MoveAsync(1, 1);
    await Until(page, "which goes with it", $"() => {Tips} === 'hidden'");
    await page.Locator("svg.recharts-surface").FocusAsync();
    await Until(page, "the keyboard begins at the first row", $"() => {Tips} === 'visible' && {Shown}.startsWith('January')");
    await page.Keyboard.PressAsync("ArrowRight");
    await page.Keyboard.PressAsync("ArrowRight");
    await Until(page, "and its arrows go on", $"() => {Shown}.startsWith('March')");
    await page.Keyboard.PressAsync("Escape");
    await Until(page, "Escape puts it away", $"() => {Tips} === 'hidden'");
    await page.Keyboard.PressAsync("ArrowLeft");
    await Until(page, "until another row is meant", $"() => {Tips} === 'visible' && {Shown}.startsWith('February')");
}

async Task Carousels()
{
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/view/carousel-api");
    await Live(page);
    const string At = "(() => { const v = document.querySelector('[data-rask-slides-view]'), b = v.getBoundingClientRect(); return [...document.querySelectorAll('[data-slot=carousel-item] > *')].findIndex(s => Math.abs(s.getBoundingClientRect().left - b.left) < 3); })()";
    var (previous, next) = (page.Locator("[data-slot=carousel-previous]"), page.Locator("[data-slot=carousel-next]"));
    await Until(page, "it begins at the first, and there is nothing before it", $"() => {At} === 0 && document.querySelector('[data-slot=carousel-previous]').disabled && !document.querySelector('[data-slot=carousel-next]').disabled");
    await Until(page, "the page knows how many there are", "() => document.body.textContent.includes('Slide 1 of 5')");
    await Shot(page, "carousel");
    await next.ClickAsync();
    await Until(page, "the button goes to the next", $"() => {At} === 1 && document.body.textContent.includes('Slide 2 of 5')");
    await next.FocusAsync();
    await page.Keyboard.PressAsync("ArrowRight");
    await Until(page, "an arrow key does too", $"() => {At} === 2");
    await page.Keyboard.PressAsync("ArrowLeft");
    await page.Keyboard.PressAsync("ArrowLeft");
    await Until(page, "and back", $"() => {At} === 0 && document.body.textContent.includes('Slide 1 of 5')");

    var box = (await page.Locator("[data-rask-slides-view]").BoundingBoxAsync())!;
    await page.Mouse.MoveAsync(box.X + box.Width - 20, box.Y + 40);
    await page.Mouse.DownAsync();
    await page.Mouse.MoveAsync(box.X + 20, box.Y + 40, new() { Steps = 5 });
    await page.Mouse.UpAsync();
    await Until(page, "the mouse pulls the next one in", $"() => {At} === 1 && document.body.textContent.includes('Slide 2 of 5')");
    for (var i = 0; i < 3; i++)
    {
        await next.ClickAsync();
    }

    await Until(page, "there is nothing after the last", $"() => {At} === 4 && document.querySelector('[data-slot=carousel-next]').disabled");

    // One under another, two at a time: five slides have four places in nova. Vega's cards are higher than half the view, so the last place is one of its own.
    await page.GotoAsync(url + "/view/carousel-orientation");
    await Live(page);
    await Shot(page, "carousel-vertical");
    for (var i = 0; i < (look == "vega" ? 4 : 3); i++)
    {
        await page.Locator("[data-slot=carousel-next]").ClickAsync();
    }

    await Until(page, "it goes down to the last two", "() => document.querySelector('[data-slot=carousel-next]').disabled && (() => { const v = document.querySelector('[data-rask-slides-view]'); return v.scrollTop > 0 && v.scrollLeft === 0; })()");
}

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

async Task Navigation()
{
    const string Open_ = "[...document.querySelectorAll('[data-rask-navigation-panel]')].filter(p => p.matches(':popover-open'))";
    const string Still = $"{Open_}.every(p => p.getAnimations({{ subtree: true }}).length === 0)";
    foreach (var dark in new[] { false, true })
    {
        var shade = dark ? "-dark" : "";
        var page = await Open(1280, dark);
        await page.GotoAsync(url + "/view/navigation-menu-demo");
        await Live(page);
        var (first, second) = (page.GetByRole(AriaRole.Button, new() { Name = "Getting started" }), page.GetByRole(AriaRole.Button, new() { Name = "Components" }));
        await first.HoverAsync();
        await Until(page, "the pointer opens it", $"() => {Open_}.length === 1 && {Still} && {Open_}[0].textContent.startsWith('Introduction')");
        await second.HoverAsync();
        await Until(page, "the next one takes over from where it stood", $"() => {{ const p = {Open_}; return p.length === 1 && p[0].textContent.startsWith('Alert Dialog') && p[0].querySelector('[data-rask-managed]') !== null; }}");
        await Until(page, "and comes to rest under its own trigger, with nothing left of the last", $"() => {{ const p = {Open_}[0], t = document.querySelector('[popovertarget=' + p.id + ']'); return {Still} && !p.querySelector('[data-rask-managed]') && Math.abs(p.getBoundingClientRect().left - t.getBoundingClientRect().left) < 1 && p.style.getPropertyValue('--positioner-width') === '' && p.getBoundingClientRect().top - t.getBoundingClientRect().bottom === 8; }}");
        await Shot(page, "navigation" + shade);
        await page.Mouse.MoveAsync(1200, 700);
        await Until(page, "away from it, it closes", $"() => {Open_}.length === 0");

        await first.ClickAsync();
        await Until(page, "a press opens it", $"() => {Open_}.length === 1");
        await page.Mouse.MoveAsync(1200, 700);
        await page.WaitForTimeoutAsync(400);
        Holds("and it stays, whatever the pointer does", await page.EvaluateAsync<bool>($"() => {Open_}.length === 1"));
        await page.Mouse.ClickAsync(1200, 700);
        await Until(page, "until a press outside", $"() => {Open_}.length === 0");

        await first.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await Until(page, "the arrow goes to the next", "() => document.activeElement.textContent.trim() === 'Components'");
        await page.Keyboard.PressAsync("ArrowDown");
        await Until(page, "and down opens it", $"() => {Open_}.length === 1 && {Still}");
        await page.Keyboard.PressAsync("Tab");
        await Until(page, "Tab goes in", $"() => {Open_}[0].contains(document.activeElement) && document.activeElement.textContent.startsWith('Alert Dialog')");
        await page.Keyboard.PressAsync("ArrowDown");
        await Until(page, "the arrows go from link to link", "() => document.activeElement.textContent.startsWith('Hover Card')");
        await page.Keyboard.PressAsync("Escape");
        await Until(page, "Escape closes it and is back at its trigger", $"() => {Open_}.length === 0 && document.activeElement.textContent.trim() === 'Components'");
    }
}

// Every example on a screen of 390 px: nothing makes the page wider than the screen, and what its first trigger opens is on the screen.
async Task EveryExampleOnAPhone()
{
    var names = Regex.Matches(File.ReadAllText("src/Rask.Site.Kit/Generated/Examples.g.cs"), @"^\s+""([\w-]+)"" => ", RegexOptions.Multiline).Select(static m => m.Groups[1].Value).Distinct().ToList();
    var page = await Open(390, false);
    var wrong = new List<string>();
    foreach (var name in names)
    {
        await page.GotoAsync($"{url}/view/{name}");
        // The room a page has around what it holds: shadcn's own hit areas and margins reach a few pixels past a part.
        await page.AddStyleTagAsync(new() { Content = "body { padding: 16px }" });
        // An example that asks for more pixels than a phone has, or hangs a part outside its box, is as wide on shadcn's site.
        var asks = await page.EvaluateAsync<bool>("() => [...document.querySelectorAll('[data-example] *')].some(e => [...e.classList].some(c => /^(min-)?w-\\[(\\d+)px\\]$/.test(c) && parseInt(c.match(/\\d+/)[0]) > 358 || c === 'w-96' || /^-(right|left)-(8|9|\\d\\d)$/.test(c) && getComputedStyle(e).position === 'absolute'))");
        if (!asks && await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth") is > 390 and var wide)
        {
            wrong.Add($"{name} is {wide} px wide");
        }

        var trigger = page.Locator("[popovertarget]:visible, [commandfor][command=show-modal]:visible, [aria-haspopup]:visible").First;
        if (await trigger.CountAsync() == 0 || await trigger.IsDisabledAsync())
        {
            continue;
        }

        await Quiet(page);
        await trigger.ClickAsync();
        await page.WaitForTimeoutAsync(500);
        // The window of a dialog, or the popover itself: a drawer's, a menu's box is around the panel.
        var out_ = await page.EvaluateAsync<string[]>("""
            () => [...document.querySelectorAll(':popover-open, dialog[open] > :not(button)')].map(p => p.matches('.ui-modal') ? p.firstElementChild : p).map(p => p.dataset.slot === 'drawer-viewport' ? p.firstElementChild : p)
                .filter(p => p.dataset.slot !== 'toast-viewport' && !p.matches('[data-slot$=overlay]') && !p.closest('[data-rask-drawer-snaps]') && p.checkVisibility()).map(p => [p.dataset.slot ?? p.className, p.getBoundingClientRect()])
                .filter(([, b]) => b.width > 0 && (b.left < 0 || b.right > 390.5 || b.top < -0.5 || b.bottom > 844.5)).map(([n, b]) => `${n} at ${Math.round(b.left)},${Math.round(b.top)} to ${Math.round(b.right)},${Math.round(b.bottom)}`)
            """);
        wrong.AddRange(out_.Select(o => $"{name}: {o}"));
    }

    if (wrong.Count > 0)
    {
        throw new InvalidOperationException($"{wrong.Count} of {names.Count}\n" + string.Join('\n', wrong));
    }
}

async Task Drawers()
{
    const string Popup = "[...document.querySelectorAll('[data-slot=drawer-popup]')].filter(p => p.checkVisibility())";
    const string Still = $"{Popup}.every(p => p.getAnimations().length === 0)";
    foreach (var dark in new[] { false, true })
    {
        var shade = dark ? "-dark" : "";
        var page = await Open(1280, dark);
        await page.GotoAsync(url + "/view/drawer-demo");
        await Live(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Open Drawer" }).ClickAsync();
        var drawer = page.GetByRole(AriaRole.Dialog, new() { Name = "Pick a delivery time" });
        await drawer.WaitForAsync();
        await Until(page, "it came in from the right, 24rem wide", $"() => {Still} && {Popup}[0].getBoundingClientRect().right === innerWidth && {Popup}[0].offsetWidth === 384 && {Popup}[0].offsetHeight === innerHeight");
        await Until(page, "the panel has the focus", "() => document.activeElement.dataset.slot === 'drawer-popup'");
        await Shot(page, "drawer" + shade);
        await page.GetByText("6:00 PM – 6:15 PM").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm Delivery Time" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Delivery time confirmed" }).WaitForAsync();
        await Until(page, "it is gone, and the focus is back", $"() => {Popup}.length === 0 && document.activeElement.textContent === 'Open Drawer'");
        await page.GetByRole(AriaRole.Button, new() { Name = "Open Drawer" }).ClickAsync();
        await Until(page, "open again", $"() => {Popup}.length === 1 && {Still}");
        await page.Mouse.ClickAsync(100, 400);
        await Until(page, "a press beside it closes it", $"() => {Popup}.length === 0");

        await page.GotoAsync(url + "/view/drawer-nested");
        await Live(page);
        foreach (var name in new[] { "Open Drawer", "Open Nested Drawer", "Open Third Drawer" })
        {
            await page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();
        }

        await Until(page, "three stand behind each other", $"() => {Popup}.length === 3 && {Still} && {Popup}.map(p => p.style.getPropertyValue('--nested-drawers')).join() === '2,1,0'");
        await Until(page, "each a step back, and smaller", $"() => {{ const b = {Popup}.map(p => p.getBoundingClientRect()); return b[0].left < b[1].left && b[1].left < b[2].left && b[2].width === 384 && Math.abs(b[1].width - 384 * 0.95) < 1; }}");
        Holds("the page is dimmed once", await page.Locator("[data-slot=drawer-overlay]").CountAsync() == 1);
        Holds("what is in the one in front is seen, and behind it not", await page.EvaluateAsync<string>("() => [...document.querySelectorAll('dialog[open] > div > div > [data-slot=drawer-content]')].map(c => getComputedStyle(c).opacity).join()") == "0,0,1");
        await Shot(page, "drawer-nested" + shade);
        await page.Keyboard.PressAsync("Escape");
        await Until(page, "Escape closes the one in front", $"() => {Popup}.length === 2 && {Still}");
        await page.Mouse.ClickAsync(100, 400);
        await Until(page, "so does a press beside it", $"() => {Popup}.length === 1 && {Still} && {Popup}[0].getBoundingClientRect().width === 384 && !{Popup}[0].hasAttribute('data-nested-drawer-open') && !{Popup}[0].style.getPropertyValue('--drawer-height')");

        await page.GotoAsync(url + "/view/drawer-non-modal");
        await Live(page);
        await page.GetByRole(AriaRole.Button, new() { Name = "Non Modal" }).ClickAsync();
        await Until(page, "it came in", $"() => {Popup}.length === 1 && {Still}");
        Holds("nothing is dimmed", await page.Locator("[data-slot=drawer-overlay]").CountAsync() == 0);
        await page.Mouse.ClickAsync(100, 400);
        await page.Mouse.WheelAsync(0, 50);
        Holds("the page is in use, and it stays", await page.EvaluateAsync<bool>($"() => {Popup}.length === 1 && getComputedStyle(document.documentElement).overflow !== 'hidden' && document.elementFromPoint(100, 400).closest('.ui-modal') === null"));
        await Shot(page, "drawer-non-modal" + shade);
        await page.Keyboard.PressAsync("Escape");
        await Until(page, "Escape closes it", $"() => {Popup}.length === 0");
        await page.GetByRole(AriaRole.Button, new() { Name = "Non Modal" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await Until(page, "so does its button", $"() => {Popup}.length === 0");

        var phone = await Open(390, dark);
        await phone.GotoAsync(url + "/view/drawer-swipe-handle");
        await Live(phone);
        await Swiped(phone, "Open Drawer", 20, false);
        await Swiped(phone, null, 300, true);
        await phone.GetByRole(AriaRole.Button, new() { Name = "Open Drawer" }).ClickAsync();
        await Until(phone, "it stands", $"() => {Popup}.length === 1 && {Still}");
        await Shot(phone, "drawer-phone" + shade);
        await phone.GotoAsync(url + "/view/drawer-snap-points");
        await Live(phone);
        await phone.GetByRole(AriaRole.Button, new() { Name = "Open Snap Drawer" }).ClickAsync();
        const string Top = $"innerHeight - Math.round({Popup}[0].getBoundingClientRect().top)";
        await Until(phone, "it opens at the first of its heights", $"() => {Popup}.length === 1 && {Still} && {Top} === 496");
        await Shot(phone, "drawer-snap" + shade);
        await Drag(phone, -150);
        await Until(phone, "swiped up it stands at the next", $"() => {Still} && {Popup}[0].hasAttribute('data-expanded') && {Popup}[0].getBoundingClientRect().bottom === innerHeight");
        await Drag(phone, 150);
        await Until(phone, "and back", $"() => {Still} && !{Popup}[0].hasAttribute('data-expanded') && {Top} === 496");
        await Drag(phone, 330);
        await Until(phone, "and away", $"() => {Popup}.length === 0");
    }

    async Task Swiped(IPage page, string? opener, int by, bool goes)
    {
        if (opener is not null)
        {
            await page.GetByRole(AriaRole.Button, new() { Name = opener }).ClickAsync();
        }

        await Until(page, "it stands", $"() => {Popup}.length === 1 && {Still}");
        await Drag(page, by);
        await Until(page, goes ? "it is gone" : "it comes back", goes ? $"() => {Popup}.length === 0" : $"() => {Popup}.length === 1 && {Still} && {Popup}[0].getBoundingClientRect().bottom === innerHeight");
    }

    // By its bar, slowly: it is not thrown.
    async Task Drag(IPage page, int by)
    {
        var bar = (await page.Locator("[data-slot=drawer-swipe-handle]").BoundingBoxAsync())!;
        var (x, y) = (bar.X + (bar.Width / 2), bar.Y + (bar.Height / 2));
        var top = await page.EvaluateAsync<double>($"() => {Popup}[0].getBoundingClientRect().top");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y);
        for (var step = 1; step <= 10; step++)
        {
            await page.Mouse.MoveAsync(x, y + (by * step / 10f));
            await page.WaitForTimeoutAsync(60);
        }

        if (by > 0)
        {
            await Until(page, "it follows", $"() => Math.abs({Popup}[0].getBoundingClientRect().top - {(top + by).ToString(System.Globalization.CultureInfo.InvariantCulture)}) < 1");
        }

        await page.WaitForTimeoutAsync(120);
        await page.Mouse.UpAsync();
    }
}

async Task ToastsOverADialog()
{
    const string Seen = "[...document.querySelectorAll('[data-slot=toast]:not([data-rask-managed])')].filter(t => t.style.display !== 'none')";
    var page = await Open(1280, false);
    await page.GotoAsync(url + "/refusals");
    await Live(page);
    await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
    await page.GetByRole(AriaRole.Button, new() { Name = "Refused" }).ClickAsync();
    await page.GetByText("Another sender has this name.").First.WaitForAsync();
    Holds("a screen reader hears it", await page.EvaluateAsync<bool>("() => document.querySelector('dialog[open]').contains(document.querySelector('[role=alert]'))"));
    await Shot(page, "toast-dialog");
    await page.Locator("[data-slot=toast-action]").ClickAsync();
    await Until(page, "its button was pressed, and it is gone", $"() => {Seen}.length === 0 && document.querySelector('dialog[open]')");

    await page.GetByRole(AriaRole.Button, new() { Name = "Refused" }).ClickAsync();
    await page.Locator("[data-slot=toast-close]").ClickAsync();
    await Until(page, "its cross closes it and not the dialog", $"() => {Seen}.length === 0 && document.querySelector('dialog[open]')");

    await page.GetByRole(AriaRole.Button, new() { Name = "Refused" }).ClickAsync();
    await Until(page, "it is there", $"() => {Seen}.length === 1");
    await page.Keyboard.PressAsync("F6");
    await page.Keyboard.PressAsync("Tab");
    await Until(page, "the keyboard goes to it", "() => document.activeElement.dataset.slot === 'toast'");
    await page.Keyboard.PressAsync("Escape");
    await Until(page, "Escape puts away the toast the reader is on, and no more", $"() => {Seen}.length === 0 && document.querySelector('dialog[open]') && document.activeElement.textContent === 'Refused'");

    await page.GetByRole(AriaRole.Button, new() { Name = "More" }).ClickAsync();
    await page.GetByRole(AriaRole.Button, new() { Name = "Say" }).ClickAsync();
    await Until(page, "over the one in front too", $"() => {Seen}.length === 1 && document.elementFromPoint({Seen}[0].getBoundingClientRect().left + 40, {Seen}[0].getBoundingClientRect().top + 20)?.closest('[data-slot=toast]')");
    await page.Keyboard.PressAsync("Escape");
    await Until(page, "Escape in the dialog closes the dialog, and the toast stays", $"() => document.querySelectorAll('dialog[open]').length === 1 && {Seen}.length === 1");
    await page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
    await page.GetByText("Saved 2 times").WaitForAsync();
    await page.Keyboard.PressAsync("Escape");
    await Until(page, "with no dialog the toasts are where the page drew them", $"() => !document.querySelector('dialog[open]') && {Seen}.length === 2 && !document.querySelector('[data-rask-toaster]').closest('dialog') && {Seen}.every(t => t.checkVisibility())");
    await page.GetByRole(AriaRole.Button, new() { Name = "Edit" }).ClickAsync();
    await Until(page, "a dialog opened later has them too", $"() => document.querySelector('dialog[open]').contains({Seen}[0])");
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
