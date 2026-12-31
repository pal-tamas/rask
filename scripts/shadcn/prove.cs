#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// The kit's look in a layer under Tailwind's utilities, held against shadcn's own way (its classes in the markup, tailwind-merge) in a browser.
//   dotnet run scripts/shadcn/generate.cs -- --yardstick <file>
//   dotnet run scripts/shadcn/prove.cs -- <file> <work folder> [<folder with nova-docs-*.txt of pictures.cs>] [--rest] [--phone] [--look=nova|vega] [--theme=light|dark]
// 1. Same page twice, our classes and shadcn's: every computed property of every element is the same, at rest and in each state.
//    With the folder, so is every example of the docs, as the site draws it.
// 2. A class at the call site does to ours what it does to shadcn's, on every part it is tried on.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

var width = args.Contains("--phone") ? 390 : 1000;
var rules = JsonNode.Parse(File.ReadAllText(args[0]))!.AsObject();
var work = Directory.CreateDirectory(args[1]).FullName;
var root = Directory.GetCurrentDirectory();
var tailwind = Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/tailwind"), "tailwindcss-*", SearchOption.AllDirectories)
    .Where(static f => !Path.GetFileName(f).StartsWith('.')).Order(StringComparer.Ordinal).Last();

string[] variants = ["default", "outline", "secondary", "ghost", "destructive", "link"];
string[] sizes = ["default", "xs", "sm", "lg", "icon", "icon-xs", "icon-sm", "icon-lg"];
const string Icon = "<svg width=24 height=24 viewBox='0 0 24 24'></svg>";

var page = new StringBuilder();
foreach (var variant in variants)
{
    foreach (var size in sizes)
    {
        page.Append($"<button class='{{button}} {{button-variant-{variant}}} {{button-size-{size}}} @@'>{Icon}<i>Save</i></button>");
        page.Append($"<button aria-expanded=true aria-invalid=true class='{{button}} {{button-variant-{variant}}} {{button-size-{size}}} @@'><svg data-icon=inline-start></svg>Save<svg data-icon=inline-end></svg></button>");
        page.Append($"<button disabled class='{{button}} {{button-variant-{variant}}} {{button-size-{size}}} @@'>Save</button>");
    }
}

foreach (var state in new[] { "", "disabled", "aria-invalid=true" })
{
    page.Append($"<div><input data-slot=input class='{{input}} @@' value=a {state}><textarea class='{{textarea}} @@' {state}>a</textarea><input type=file class='{{input}} @@' {state}></div>");
}

foreach (var orientation in new[] { "vertical", "horizontal", "responsive" })
{
    foreach (var state in new[] { "", "data-invalid=true", "data-disabled=true" })
    {
        page.Append($"""
            <fieldset data-slot=field-set class='{"{field-set}"} @@'><legend data-slot=field-legend data-variant=legend class='{"{field-legend}"} @@'>L</legend><p data-slot=field-description class='{"{field-description}"} @@'>d</p>
            <div data-slot=field-group class='{"{field-group}"} @@'>
              <div role=group data-slot=field data-orientation={orientation} {state} class='{"{field}"} {$"{{field-orientation-{orientation}}}"} @@'><label data-slot=field-label class='{"{label}"} {"{field-label}"} @@'>Name</label><input data-slot=input class='{"{input}"} @@'><p data-slot=field-description class='{"{field-description}"} @@'>Text <a href=#>link</a></p><div data-slot=field-error class='{"{field-error}"} @@'>no</div></div>
              <div role=group data-slot=field data-orientation={orientation} {state} class='{"{field}"} {$"{{field-orientation-{orientation}}}"} @@'><button role=checkbox data-slot=checkbox data-checked class='{"{checkbox}"} @@'><span data-slot=checkbox-indicator class='{"{checkbox-indicator}"} @@'>{Icon}</span></button><div data-slot=field-content class='{"{field-content}"} @@'><label data-slot=field-label class='{"{label}"} {"{field-label}"} @@'>Name</label><p data-slot=field-description class='{"{field-description}"} @@'>Text</p></div></div>
              <div data-slot=field-separator class='{"{field-separator}"} @@'><div data-slot=separator data-orientation=horizontal class='{"{separator}"} {"{field-separator-separator}"} @@'></div><span class='{"{field-separator-content}"} @@'>or</span></div>
              <label data-slot=field-label class='{"{label}"} {"{field-label}"} @@'><div data-slot=field data-orientation=horizontal class='{"{field}"} {"{field-orientation-horizontal}"} @@'><div class='{"{field-title}"} @@'>t</div><button role=switch data-slot=switch data-size=default data-checked class='{"{switch}"} @@'><span data-checked class='{"{switch-thumb}"} @@'></span></button></div></label>
              <div role=group data-slot=field data-orientation={orientation} class='{"{field}"} {$"{{field-orientation-{orientation}}}"} @@'><button class='{"{button}"} {"{button-variant-outline}"} {"{button-size-default}"} @@'>Save</button></div>
            </div></fieldset>
            """);
    }
}

page.Append($"""
    <div data-slot=table-container class='{"{table-container}"} @@'><table data-slot=table class='{"{table}"} @@'><thead class='{"{table-header}"} @@'><tr class='{"{table-row}"} @@'><th class='{"{table-head}"} @@'>A</th></tr></thead><tbody class='{"{table-body}"} @@'><tr class='{"{table-row}"} @@' data-state=selected><td class='{"{table-cell}"} @@'>a</td></tr><tr class='{"{table-row}"} @@'><td class='{"{table-cell}"} @@'>a</td></tr></tbody></table></div>
    <div data-slot=empty class='{"{empty}"} @@'><div class='{"{empty-header}"} @@'><div class='{"{empty-media}"} {"{empty-media-variant-icon}"} @@'>{Icon}</div><div class='{"{empty-title}"} @@'>t</div><div class='{"{empty-description}"} @@'>t</div></div><div class='{"{empty-content}"} @@'>c</div></div>
    <div data-slot=dropdown-menu-content data-open data-side=bottom class='{"{dropdown-menu-content}"} @@'><div data-slot=dropdown-menu-item data-variant=default class='{"{dropdown-menu-item}"} @@'>{Icon} a</div><div data-slot=dropdown-menu-item data-variant=destructive class='{"{dropdown-menu-item}"} @@'>{Icon} a</div><div class='{"{dropdown-menu-separator}"} @@'></div></div>
    <div data-slot=popover-content data-open data-side=bottom class='{"{popover-content}"} @@'>p</div>
    <div data-slot=dialog-content data-open class='{"{dialog-content}"} @@'><div class='{"{dialog-header}"} @@'><h2 class='{"{dialog-title}"} @@'>t</h2><p class='{"{dialog-description}"} @@'>d</p></div><div class='{"{dialog-footer}"} @@'><button class='{"{button}"} {"{button-variant-outline}"} {"{button-size-default}"} @@'>x</button></div><button class='{"{button}"} {"{button-variant-ghost}"} {"{button-size-icon-sm}"} {"{dialog-close}"} @@'>{Icon}</button></div>
    <div data-slot=alert-dialog-content data-size=default data-open class='{"{alert-dialog-content}"} @@'><div class='{"{alert-dialog-header}"} @@'><h2 class='{"{alert-dialog-title}"} @@'>t</h2><p class='{"{alert-dialog-description}"} @@'>d</p></div><div class='{"{alert-dialog-footer}"} @@'><button class='{"{button}"} {"{button-variant-outline}"} {"{button-size-default}"} {"{alert-dialog-cancel}"} @@'>x</button></div></div>
    <div data-slot=sheet-content data-side=right data-open class='{"{sheet-content}"} @@'><div class='{"{sheet-header}"} @@'><h2 class='{"{sheet-title}"} @@'>t</h2></div><div class='{"{sheet-footer}"} @@'><button class='{"{button}"} {"{button-variant-default}"} {"{button-size-default}"} @@'>x</button></div><button class='{"{button}"} {"{button-variant-ghost}"} {"{button-size-icon-sm}"} {"{sheet-close}"} @@'>{Icon}</button></div>
    <div data-slot=input-group class='{"{input-group}"} @@'><input data-slot=input-group-control class='{"{input}"} {"{input-group-input}"} @@'><div data-slot=input-group-addon data-align=inline-end class='{"{input-group-addon}"} {"{input-group-addon-align-inline-end}"} @@'><button class='{"{button}"} {"{button-variant-ghost}"} {"{button-size-xs}"} {"{input-group-button}"} @@'>{Icon}</button></div></div>
    <button data-slot=select-trigger data-size=default class='{"{select-trigger}"} @@'><span data-slot=select-value class='{"{select-value}"} @@'>v</span></button><div data-slot=select-content data-open data-side=bottom class='{"{select-content}"} @@'><div data-slot=select-item class='{"{select-item}"} @@'>v</div></div>
    """);

// What a call site writes, and the property it is about.
(string Class, string Property)[] calls =
[
    ("w-full", "width"), ("w-40", "width"), ("h-14", "height"), ("p-7", "padding-left"), ("px-9", "padding-left"), ("m-3", "margin-top"), ("rounded-none", "border-top-left-radius"),
    ("rounded-full", "border-top-left-radius"), ("border-4", "border-top-width"), ("border-red-500", "border-top-color"), ("bg-red-500", "background-color"), ("text-red-500", "color"),
    ("text-2xl", "font-size"), ("font-bold", "font-weight"), ("leading-9", "line-height"), ("gap-7", "column-gap"), ("flex", "display"), ("hidden", "display"), ("items-end", "align-items"),
    ("justify-end", "justify-content"), ("absolute", "position"), ("opacity-40", "opacity"), ("shadow-lg", "box-shadow"), ("underline", "text-decoration-line"), ("min-w-80", "min-width"),
    ("max-w-20", "max-width"), ("whitespace-normal", "white-space-collapse"), ("overflow-auto", "overflow-x"), ("z-10", "z-index"), ("tracking-wide", "letter-spacing"), ("md:w-60", "width"), ("dark:bg-red-500", "background-color"),
];

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var failed = 0;
// --look=nova, --theme=light: only those, so that a run of its own can have each.
string[] looks = [.. new[] { "nova", "vega" }.Where(look => !args.Any(static a => a.StartsWith("--look=", StringComparison.Ordinal)) || args.Contains("--look=" + look))];
string[] themes = [.. new[] { "", "dark" }.Where(theme => !args.Any(static a => a.StartsWith("--theme=", StringComparison.Ordinal)) || args.Contains("--theme=" + (theme.Length == 0 ? "light" : theme)))];
foreach (var look in args.Contains("--rest") ? [] : looks) // --rest: only the examples, only at rest
{
    var ours = Fill(page.ToString(), name => (string)rules[name]!["ours"]!, "");
    var theirs = Regex.Replace(Fill(page.ToString(), name => ((string)rules[name]![look]!).Replace("'", "&#39;", StringComparison.Ordinal), ""), "class='([^']*)'", static m => $"class='{Merge(m.Groups[1].Value)}'");
    var kit = Path.Combine(root, "src/Rask.Ui/Styles/generated");
    var words = string.Join(' ', calls.Select(static c => c.Class));
    var layered = Sheet($"@import \"tailwindcss\" source(none);\n@import \"{kit}/theme.css\";\n@import \"{kit}/../kit.css\";\n@import \"{kit}/../parts.css\";\n@import \"{kit}/{look}.css\";\n@source inline(\"{words}\");");
    File.WriteAllText(Path.Combine(work, "theirs.html"), theirs.Replace("&#39;", "'", StringComparison.Ordinal));
    var classed = Sheet($"@import \"tailwindcss\" source(none);\n{Unmarked(Path.Combine(kit, ".."))}@source \"{work}/theirs.html\";\n@source inline(\"{words}\");");
    Console.WriteLine($"{look}: our sheet {layered.Length / 1024} KB, shadcn's for the same page {classed.Length / 1024} KB; our markup {ours.Length / 1024} KB, shadcn's {theirs.Length / 1024} KB");

    foreach (var dark in themes)
    {
        var a = await Open(ours, layered, dark);
        var b = await Open(theirs, classed, dark);
        var which = await a.EvaluateAsync<string[]>("() => [...document.body.querySelectorAll('*')].map(e => e.tagName + ' ' + e.getAttribute('class'))");
        failed += Compare($"{look} {dark} at rest", await Styles(a), await Styles(b), which);
        foreach (var state in new[] { "hover", "focus-visible,focus", "active" })
        {
            await Force(a, state.Split(','));
            await Force(b, state.Split(','));
            failed += Compare($"{look} {dark} {state}", await Styles(a), await Styles(b), which);
        }
    }

    // The call site: each class on every element of the page, beside ours and merged into shadcn's.
    var (tried, lost) = (0, new List<string>());
    foreach (var (call, property) in calls)
    {
        var with = await Open(Fill(page.ToString(), name => (string)rules[name]!["ours"]!, call), layered, "dark");
        var merged = await Open(Regex.Replace(Fill(page.ToString(), name => ((string)rules[name]![look]!).Replace("'", "&#39;", StringComparison.Ordinal), call), "class='([^']*)'", static m => $"class='{Merge(m.Groups[1].Value)}'"), classed, "dark");
        const string Read = "property => [...document.body.querySelectorAll('[class]')].map(e => e.getAttribute('class') + ' -> ' + getComputedStyle(e).getPropertyValue(property))";
        var (mine, other) = (await with.EvaluateAsync<string[]>(Read, property), await merged.EvaluateAsync<string[]>(Read, property));
        tried += mine.Length;
        lost.AddRange(mine.Zip(other).Where(static p => p.First.Split(" -> ")[1] != p.Second.Split(" -> ")[1]).Select(p => $"{call}: {p.First} not {p.Second.Split(" -> ")[1]}"));
        await with.CloseAsync();
        await merged.CloseAsync();
    }

    // `dark:bg-…` said of a switch that is off: shadcn's own colour for that state covers it, since both weigh the same and the state's comes later. Here the
    // call site's counts. Weighing ours more would also cover `dark:data-unchecked:bg-…`, which shadcn's merge lets through.
    var switches = lost.RemoveAll(static l => Regex.IsMatch(l, @"^dark:bg-[\w-]+: ui-switch"));
    Console.WriteLine($"{look}: {tried} call-site classes tried on {calls.Length} kinds, {lost.Count} not as shadcn's, {switches} that count on a switch that is off, where shadcn's do nothing");
    foreach (var line in lost.Take(12))
    {
        Console.WriteLine("   " + line);
    }

    failed += lost.Count;
}

// Every example, as it was drawn: our classes, and the same markup with shadcn's in their place.
if (args.Length > 2)
{
    var known = rules.Where(static r => r.Value is not null).ToDictionary(static r => ((string)r.Value!["ours"]!).Split(' ')[0], static r => r.Value!, StringComparer.Ordinal);
    var kit = Path.Combine(root, "src/Rask.Ui/Styles");
    foreach (var look in looks)
    {
        var drawn = Directory.EnumerateFiles(args[2], "nova-docs-*.txt").Order(StringComparer.Ordinal).SelectMany(File.ReadAllLines).Select(static l => l.Split('\t')).DistinctBy(static l => l[0]).ToList();
        var ours = string.Concat(drawn.Select(static l => $"<section data-example=\"{l[0]}\" style=\"padding:16px\">{Shown(l[1])}</section>"));
        var theirs = Regex.Replace(ours, "class=\"([^\"]*)\"", m => "class=\"" + System.Net.WebUtility.HtmlEncode(Merge(string.Join(' ', System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Split(' ').Select(c => known.TryGetValue(c, out var rule) ? (string)rule[look]! : c)))) + "\"");
        File.WriteAllText(Path.Combine(work, "examples-ours.html"), System.Net.WebUtility.HtmlDecode(ours));
        File.WriteAllText(Path.Combine(work, "examples-theirs.html"), System.Net.WebUtility.HtmlDecode(theirs));
        var layered = Sheet($"@import \"tailwindcss\" source(none);\n@import \"{kit}/generated/theme.css\";\n@import \"{kit}/kit.css\";\n@import \"{kit}/parts.css\";\n@import \"{kit}/generated/{look}.css\";\n@source \"{work}/examples-ours.html\";");
        var classed = Sheet($"@import \"tailwindcss\" source(none);\n{Unmarked(kit)}@source \"{work}/examples-theirs.html\";");
        foreach (var dark in themes)
        {
            var a = await Open(ours, layered, dark);
            var b = await Open(theirs, classed, dark);
            var which = await a.EvaluateAsync<string[]>("() => [...document.body.querySelectorAll('*')].map(e => (e.closest('[data-example]')?.dataset.example ?? '') + ' ' + e.tagName + ' ' + e.getAttribute('class'))");
            failed += Compare($"examples {look} {dark} at rest", await Styles(a), await Styles(b), which);
            foreach (var state in args.Contains("--rest") ? [] : new[] { "hover", "focus-visible,focus", "active" })
            {
                await Force(a, state.Split(','));
                await Force(b, state.Split(','));
                failed += Compare($"examples {look} {dark} {state}", await Styles(a), await Styles(b), which);
            }
        }
    }
}

// A popup is shown to be measured: in the page's flow, as only the top layer would hold it.
static string Shown(string html) => Regex.Replace(html, " popover=\"[a-z]*\"| hidden=\"\"", "").Replace("ui-popup ", "", StringComparison.Ordinal).Replace("<dialog ", "<dialog open ", StringComparison.Ordinal);

Console.WriteLine(failed == 0 ? "holds" : $"{failed} differences");
return failed == 0 ? 0 : 1;

string Fill(string html, Func<string, string> name, string call) =>
    Regex.Replace(html, @"\{([a-z][\w-]*)\}", m => rules.ContainsKey(m.Groups[1].Value) ? name(m.Groups[1].Value) : throw new KeyNotFoundException(m.Groups[1].Value)).Replace("@@", call, StringComparison.Ordinal);

// The kit's own sheets for shadcn's side of the page, without the tag that lets a class at the call site be told from a part's own: shadcn's variants
// weigh nothing, and with the tag one would win where shadcn's own order says another.
string Unmarked(string kit)
{
    var css = new StringBuilder();
    foreach (var name in new[] { "generated/theme.css", "kit.css", "parts.css" })
    {
        var copy = Path.Combine(work, "unmarked-" + Path.GetFileName(name));
        File.WriteAllText(copy, File.ReadAllText(Path.Combine(kit, name)).Replace(":not(ui)", "", StringComparison.Ordinal));
        css.Append(CultureInfo.InvariantCulture, $"@import \"{copy}\";\n");
    }

    return css.ToString();
}

string Sheet(string css)
{
    var input = Path.Combine(work, "in.css");
    var output = Path.Combine(work, "out.css");
    File.WriteAllText(input, css);
    using var process = Process.Start(new ProcessStartInfo(tailwind, ["-i", input, "-o", output]) { RedirectStandardError = true, WorkingDirectory = work })!;
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? File.ReadAllText(output) : throw new InvalidOperationException(error);
}

async Task<IPage> Open(string html, string css, string mode)
{
    var opened = await browser.NewPageAsync(new() { ViewportSize = new() { Width = width, Height = 900 }, ReducedMotion = ReducedMotion.Reduce });
    await opened.SetContentAsync($"<html class='{mode}'><head><style>{css}</style><style>*,*::before,*::after{{transition:none!important;animation:none!important}}</style></head><body>{html}</body></html>");
    // What each call-site class declares, from the sheet itself.
    await opened.EvaluateAsync("""
        () => { window.said = {}; const read = (rules, name) => { for (const r of rules) { if (r.cssRules && !(r instanceof CSSStyleRule)) read(r.cssRules, name); else if (r instanceof CSSStyleRule) {
          const own = r.selectorText.replaceAll('\\', '').slice(1); const list = window.said[own] ??= []; const walk = s => { for (const d of s.style) list.push(d + ':' + s.style.getPropertyValue(d)); for (const i of s.cssRules ?? []) if (i.style) walk(i); else if (i.cssRules) for (const j of i.cssRules) if (j.style) walk(j); };
          walk(r); } } }; for (const sheet of document.styleSheets) read(sheet.cssRules); }
        """);
    return opened;
}

// Every element's every property, custom ones left out: Tailwind's own variables differ where the look does not.
// Some elements at a time: all of the examples' at once is more than the browser can hand over.
static async Task<string[]> Styles(IPage opened)
{
    var all = new List<string>();
    for (int count = await opened.EvaluateAsync<int>("() => document.body.querySelectorAll('*').length"), at = 0; at < count; at += 400)
    {
        all.AddRange(await opened.EvaluateAsync<string[]>("""
            at => [...document.body.querySelectorAll('*')].slice(at, at + 400).flatMap(el => ['', '::before', '::after', '::placeholder', '::file-selector-button'].map(p => { const s = getComputedStyle(el, p || null); return [...s].filter(n => !n.startsWith('--') && !n.startsWith('transition') && !n.startsWith('animation') && n !== 'will-change').map(n => n + ':' + s.getPropertyValue(n)).join('\n'); }))
            """, at));
    }

    return [.. all];
}

static async Task Force(IPage opened, string[] states)
{
    var devtools = await opened.Context.NewCDPSessionAsync(opened);
    await devtools.SendAsync("DOM.enable");
    await devtools.SendAsync("CSS.enable");
    var root = (await devtools.SendAsync("DOM.getDocument"))!.Value.GetProperty("root").GetProperty("nodeId").GetInt32();
    var nodes = (await devtools.SendAsync("DOM.querySelectorAll", new() { ["nodeId"] = root, ["selector"] = "body *" }))!.Value.GetProperty("nodeIds").EnumerateArray().Select(static n => n.GetInt32()).ToArray();
    foreach (var some in nodes.Chunk(500))
    {
        await Task.WhenAll(some.Select(node => devtools.SendAsync("CSS.forcePseudoState", new() { ["nodeId"] = node, ["forcedPseudoClasses"] = states })));
    }
}

// An element that differs is said once, with what differs of it; one whose difference has a reason is counted under that.
int Compare(string what, string[] ours, string[] theirs, string[] which)
{
    var different = new Dictionary<string, int>(StringComparer.Ordinal);
    var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
    var elements = 0;
    foreach (var element in ours.Index().Where(one => one.Item != theirs[one.Index]).GroupBy(static one => one.Index / 5))
    {
        elements++;
        var says = element.SelectMany(one => one.Item.Split('\n').Zip(theirs[one.Index].Split('\n')).Where(static p => p.First != p.Second)).ToList();
        var of = which[element.Key] + (element.All(static one => one.Index % 5 == 1) ? " ::before" : "");
        if (Reasons().FirstOrDefault(r => r.Of.IsMatch(of) && says.TrueForAll(p => r.What.IsMatch(p.First))) is { Why: { } why })
        {
            reasons[why] = reasons.GetValueOrDefault(why) + 1;
            elements--;
            continue;
        }

        var key = $"({which[element.Key]}) {string.Join("; ", says.Take(4).Select(static p => p.First + " | " + p.Second))}{(says.Count > 4 ? $" and {says.Count - 4} more" : "")}";
        different[key] = different.GetValueOrDefault(key) + 1;
    }

    Console.WriteLine($"{what}: {ours.Length / 5} elements, {elements} differ{string.Concat(reasons.Select(static r => $", {r.Value} {r.Key}"))}");
    foreach (var (key, count) in different.OrderByDescending(static d => d.Value).Take(60))
    {
        Console.WriteLine($"   {count} x {key}");
    }

    return elements;
}

static (Regex Of, Regex What, string Why)[] Reasons() =>
[
    (new(" ui-menu-flyout "), new("^(width|inline-size):"), "as wide as their rows by themselves: Base UI's positioner says it for shadcn"),
    (new(" ui-radio-group-item .*::before$"), new("."), "draw their dot in the browser's own radio, where shadcn's has an element"),
    (new("^sidebar.* (ui-tooltip-(content|point)|svg lucide lucide-chevron)"), new("."), "are a row's bubble, unseen while the words beside its icon are: shadcn's stands at the end of the page"),
    (new(" ui-select-(trigger|value)"), new("^(width|inline-size|perspective-origin|transform-origin):"), "are as wide as their field, as shadcn's: the list's own box stands between"),
    (new(" BUTTON ui-(sheet|dialog|alert-dialog)-overlay"), new("^z-index:"), "behind the window by number: it is written after it, so that the window's first field has the focus"),
];

// What tailwind-merge does to the classes of one element, for the kinds of class that meet here: the later of two that say one thing.
static string Merge(string classes)
{
    string[] text = ["text-xs", "text-sm", "text-base", "text-lg", "text-xl", "text-2xl", "text-3xl", "text-[0.8rem]"];
    var kept = new List<(string Key, string Word)>();
    foreach (var word in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
    {
        var at = 0;
        var depth = 0;
        for (var i = 0; i < word.Length; i++)
        {
            depth += word[i] is '[' or '(' ? 1 : word[i] is ']' or ')' ? -1 : 0;
            at = word[i] == ':' && depth == 0 ? i + 1 : at;
        }

        var (state, rest) = (word[..at] + (word.EndsWith('!') ? "!" : ""), word[at..].TrimEnd('!'));
        rest = rest.StartsWith("-m", StringComparison.Ordinal) ? rest[1..] : rest;
        var kind = rest.StartsWith("[--", StringComparison.Ordinal) ? rest[..rest.IndexOf(':', StringComparison.Ordinal)] : text.Contains(rest.Split('/')[0]) ? "text" : Regex.IsMatch(rest, "^text-(left|center|right|justify|start|end)$") ? "text-align" : rest.StartsWith("gap-x-", StringComparison.Ordinal) ? "gap-x" : rest.StartsWith("gap-y-", StringComparison.Ordinal) ? "gap-y" : rest is "flex" or "inline-flex" or "grid" or "block" or "hidden" ? "display" : rest is "absolute" or "relative" or "fixed" or "static" ? "position"
            : Regex.Match(rest, "^(basis|rounded|size|gap|whitespace|overflow-x|overflow-y|overflow|z|tracking|h|w|px|py|p|pl|pr|pt|pb|mx|my|mt|mb|ml|mr|m|leading|items|justify|min-w|max-w|top|right|shadow|opacity)-(?!.*(foreground))") is { Success: true } m && !Regex.IsMatch(rest, "^rounded-[tblrse]{1,2}-") ? m.Groups[1].Value
            : Regex.IsMatch(rest, @"^ring(-\d+|-\[\d+px\])?$") ? "ring" : Regex.IsMatch(rest, @"^border(-\d+)?$") ? "border": rest.StartsWith("bg-", StringComparison.Ordinal) && rest != "bg-clip-padding" && !rest.StartsWith("bg-blend-", StringComparison.Ordinal) ? "bg" : rest is "underline" or "no-underline" or "line-through" ? "decoration" : Regex.IsMatch(rest, "^font-(normal|medium|semibold|bold|light)$") ? "weight" : Regex.IsMatch(rest, "^border-(?![0-9trblxy]$|[trblxy]-)") ? "border-color" : Regex.IsMatch(rest, "^ring-(?![0-9]$)") ? "ring-color" : rest.StartsWith("text-", StringComparison.Ordinal) && rest is not ("text-balance" or "text-pretty" or "text-wrap" or "text-nowrap" or "text-ellipsis" or "text-left" or "text-center" or "text-right" or "text-start" or "text-end") ? "color" : rest;
        string[] over = kind == "text" ? ["text", "leading"] : kind == "p" ? ["p", "px", "py", "pl", "pr", "pt", "pb"] : kind == "m" ? ["m", "mx", "my", "mt", "mb", "ml", "mr"] : kind == "overflow" ? ["overflow", "overflow-x", "overflow-y"] : kind == "gap" ? ["gap", "gap-x", "gap-y"] : kind == "px" ? ["px", "pl", "pr"] : kind == "border" ? ["border", "border-t", "border-b", "border-l", "border-r"] : kind == "py" ? ["py", "pt", "pb"] : kind == "mx" ? ["mx", "ml", "mr"] : kind == "my" ? ["my", "mt", "mb"] : kind == "size" ? ["size", "w", "h"] : Regex.IsMatch(rest, @"^flex-(\d+|auto|initial|none)$") ? [kind, "shrink-0", "shrink", "grow-0", "grow"] : rest.StartsWith("line-clamp-", StringComparison.Ordinal) ? [rest, "display", "overflow"] : [kind];
        kept.RemoveAll(k => over.Any(o => k.Key == state + "|" + o));
        kept.Add((state + "|" + kind, word));
    }

    return string.Join(' ', kept.Select(static k => k.Word));
}
