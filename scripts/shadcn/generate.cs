#:package Acornima.Extras@1.9.7
#:property PublishAot=false
// Writes the pilot kit (src/Rask.Ui) from shadcn's published files in scripts/shadcn/snapshot: C# parts, their CSS in both looks,
// the icons, the examples in C# and their docs pages.
//   dotnet run scripts/shadcn/generate.cs            writes
//   dotnet run scripts/shadcn/generate.cs -- --check writes nothing; exit 1 when a file differs from what the snapshot gives, or a part shadcn changed has a half by hand
//   dotnet run scripts/shadcn/generate.cs -- --hands prints what is by hand; -- --seen says a person has looked at the changed originals
// It stops, by name, on anything it has no line for: a Base UI piece missing from Tags and Hand, a class it can't place, a file whose
// SHA-256 is not the snapshot's, a class list that is not the one shadcn's site serves.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Acornima;
using Acornima.Ast;
using Acornima.Jsx;
using Acornima.Jsx.Ast;

// ---- What a person decided, once --------------------------------------------------------------------------------------------------

// The order the CSS is written in: a part comes after the parts it is made of, so its own classes win over theirs.
string[] components =
[
    "separator", "button", "label", "input", "textarea", "input-group", "button-group", "field", "sheet", "dialog", "alert-dialog", "dropdown-menu",
    "table", "pagination", "empty", "select", "combobox", "popover", "calendar", "checkbox", "switch",
    "badge", "alert", "card", "tabs", "radio-group", "breadcrumb", "tooltip", "skeleton", "spinner", "item", "scroll-area", "progress",
    "collapsible", "accordion", "kbd", "native-select", "avatar", "aspect-ratio",
    "toggle", "toggle-group", "hover-card", "slider", "context-menu", "menubar", "input-otp", "command",
    "sidebar",
];

string[] documented = [.. components, "date-picker"]; // a recipe of several components, with a page of its own
string[] looks = ["nova", "vega"];

// The element a Base UI piece is when nothing but its look is asked of it, and the role Base UI gives it.
var tags = new Dictionary<string, (string Tag, string? Role)>(StringComparer.Ordinal)
{
    ["ButtonPrimitive"] = ("button", null), ["CommandPrimitive.Separator"] = ("div", "separator"), ["SeparatorPrimitive"] = ("div", "separator"),
    ["SheetPrimitive.Title"] = ("h2", null), ["SheetPrimitive.Description"] = ("p", null),
    ["DialogPrimitive.Title"] = ("h2", null), ["DialogPrimitive.Description"] = ("p", null),
    ["AlertDialogPrimitive.Title"] = ("h2", null), ["AlertDialogPrimitive.Description"] = ("p", null),
    ["PopoverPrimitive.Title"] = ("h2", null), ["PopoverPrimitive.Description"] = ("p", null),
    ["SelectPrimitive.Group"] = ("div", "group"), ["SelectPrimitive.GroupLabel"] = ("div", null), ["SelectPrimitive.Separator"] = ("div", "separator"),
    ["ComboboxPrimitive.GroupLabel"] = ("div", null), ["ComboboxPrimitive.Separator"] = ("div", "separator"),
    ["MenuPrimitive.Group"] = ("div", "group"), ["MenuPrimitive.GroupLabel"] = ("div", null), ["MenuPrimitive.Separator"] = ("div", "separator"),
    ["ContextMenuPrimitive.Group"] = ("div", "group"), ["ContextMenuPrimitive.GroupLabel"] = ("div", null), ["ContextMenuPrimitive.Separator"] = ("div", "separator"),
    ["ProgressPrimitive.Label"] = ("span", null), ["ProgressPrimitive.Track"] = ("div", null), ["ProgressPrimitive.Indicator"] = ("div", null),
    ["AvatarPrimitive.Root"] = ("span", null), ["AvatarPrimitive.Fallback"] = ("span", null),
};

// Written by hand in src/Rask.Ui: the generator gives them their classes (UiLook.g.cs) and no type.
string[] hand =
[
    "Input", "Textarea", "Field", "FieldError", "FieldSeparator", // the bound controls and the message are Core's
    "Sheet", "SheetTrigger", "SheetClose", "SheetPortal", "SheetOverlay", "SheetContent",
    "Dialog", "DialogTrigger", "DialogClose", "DialogPortal", "DialogOverlay", "DialogContent", "DialogFooter",
    "AlertDialog", "AlertDialogTrigger", "AlertDialogPortal", "AlertDialogOverlay", "AlertDialogContent", "AlertDialogAction", "AlertDialogCancel",
    "DropdownMenu", "DropdownMenuPortal", "DropdownMenuTrigger", "DropdownMenuContent", "DropdownMenuItem",
    "Table", "PaginationLink", "PaginationPrevious", "PaginationNext", "PaginationEllipsis",
    "Popover", "PopoverTrigger", "PopoverContent", "Checkbox", "Switch",
    "Select", "SelectValue", "SelectTrigger", "SelectContent", "SelectItem",
    "Combobox", "ComboboxInput", "ComboboxContent", "ComboboxList", "ComboboxItem", "ComboboxEmpty",
    "ComboboxValue", "ComboboxTrigger", "ComboboxGroup", "ComboboxClear", /* the input draws it: ShowClear */ "ComboboxChips", "ComboboxChip", "ComboboxChipsInput",
    "Calendar", "CalendarDayButton",
    "DropdownMenuSub", "DropdownMenuSubTrigger", "DropdownMenuSubContent", "DropdownMenuCheckboxItem", "DropdownMenuRadioGroup", "DropdownMenuRadioItem",
    "InputGroupButton", "InputGroupInput", "InputGroupTextarea",
    "Tabs", "TabsList", "TabsTrigger", "TabsContent", "RadioGroup", "RadioGroupItem", "Tooltip", "TooltipTrigger", "TooltipContent",
    "ScrollArea", "Progress", "ProgressValue", "Collapsible", "CollapsibleTrigger", "CollapsibleContent",
    "Accordion", "AccordionItem", "AccordionTrigger", "AccordionContent", "NativeSelect", "NativeSelectOption", "NativeSelectOptGroup", "AvatarImage",
    "Toggle", "ToggleGroup", "ToggleGroupItem", "HoverCard", "HoverCardTrigger", "HoverCardContent", "Slider",
    "ContextMenu", "ContextMenuTrigger", "ContextMenuContent", "ContextMenuItem", "ContextMenuSub", "ContextMenuSubTrigger", "ContextMenuSubContent",
    "ContextMenuCheckboxItem", "ContextMenuRadioGroup", "ContextMenuRadioItem",
    "Menubar", "MenubarMenu", "MenubarTrigger", "MenubarContent", "MenubarItem", "MenubarSub", "MenubarSubTrigger", "MenubarSubContent",
    "MenubarCheckboxItem", "MenubarRadioGroup", "MenubarRadioItem",
    "SidebarProvider", "Sidebar", "SidebarTrigger", "SidebarRail", "SidebarInput", "SidebarGroupLabel", "SidebarGroupAction", "SidebarMenuButton", "SidebarMenuAction",
    "SidebarMenuSkeleton", "SidebarMenuSubButton",
    "InputOTP", "InputOTPSlot", "Command", "CommandDialog", "CommandInput", "CommandList", "CommandEmpty", "CommandGroup", "CommandItem",
];

// Of these, `x ? "…" : "…"` and `x && "…"` in a class list are rules of their own, -when and -else: the part written by hand asks the question.
string[] forks = ["Sidebar", "SidebarMenuAction"];

// Parts with nothing to be in Rask: what they do is there without them. An example is written without them.
string[] nothing =
[
    "ScrollBar", // the browser's own bar shows on whichever side the content runs over
    "TooltipProvider", // it hands a delay down, and there is none
    "SelectScrollUpButton", "SelectScrollDownButton", // the list scrolls under the wheel, the finger and the keys, as every list of the browser
    "ComboboxCollection", // the rows of a group are written in it
    "DropdownMenuPortal", "SheetPortal", "DialogPortal", "AlertDialogPortal", "ContextMenuPortal", "MenubarPortal", // the browser's top layer is where a popup is
];

// Of the engines still to come: their classes are written, no type is.
string[] later = [];

// Props that mean something else in Rask, and ones a part does not take.
var inputTypes = new Dictionary<string, string>(StringComparer.Ordinal) { ["email"] = "Email", ["password"] = "Password", ["file"] = "File", ["tel"] = "Tel", ["text"] = "Text", ["date"] = "Date", ["url"] = "Url", ["number"] = "Number", ["search"] = "Search" };

// States Core or the browser says in another way than Base UI does.
var says = new Dictionary<string, (string From, string To)[]>(StringComparer.Ordinal)
{
    // Rows Base UI focuses as the pointer goes over them. Core lights the row and leaves the focus where it was.
    ["SelectItem"] = [("focus:", "data-highlighted:")], ["DropdownMenuItem"] = [("focus:", "data-highlighted:")],
    ["DropdownMenuCheckboxItem"] = [("focus:", "data-highlighted:")], ["DropdownMenuRadioItem"] = [("focus:", "data-highlighted:")],
    ["DropdownMenuSubTrigger"] = [("focus:", "data-highlighted:")],
    // The thumb's focus is its input's, the browser's own.
    ["Slider"] = [("focus-visible:", "has-focus-visible:"), ("disabled:", "has-disabled:")],
    ["ContextMenuItem"] = [("focus:", "data-highlighted:")], ["ContextMenuCheckboxItem"] = [("focus:", "data-highlighted:")],
    ["ContextMenuRadioItem"] = [("focus:", "data-highlighted:")], ["ContextMenuSubTrigger"] = [("focus:", "data-highlighted:")],
    ["MenubarItem"] = [("focus:", "data-highlighted:")], ["MenubarCheckboxItem"] = [("focus:", "data-highlighted:")],
    ["MenubarRadioItem"] = [("focus:", "data-highlighted:")], ["MenubarSubTrigger"] = [("focus:", "data-highlighted:")],
    ["SidebarMenuButton"] = [("data-open:", "aria-expanded:")],
    ["TabsTrigger"] = [("data-active:", "data-chosen:")],
    // The browser's own checkbox and radio: ticked is :checked.
    ["Checkbox"] = [("data-checked:", "native-checked:"), ("aria-checked:", "native-checked:")], ["RadioGroupItem"] = [("data-checked:", "native-checked:"), ("aria-checked:", "native-checked:")],
    ["Switch"] = [("data-checked:", "native-checked:"), ("data-unchecked:", "not-native-checked:"), ("data-disabled:", "disabled:")], ["FieldLabel"] = [("has-data-checked:", "has-native-checked:")],
    // Core lights the command, and says so by its own name.
    ["CommandItem"] = [("data-selected:", "data-highlighted:")], ["CommandShortcut"] = [("group-data-selected/", "group-data-active/")],
    // A cell is an input of its own: the one the reader is in has the focus, and the browser draws the caret in it.
    ["InputOTPSlot"] = [("data-[active=true]:", "focus:")],
    // The browser's own <details> opens, and its <summary> has no aria-expanded to read.
    ["AccordionTrigger"] = [("group-aria-expanded/accordion-trigger:", "[details[open]>summary_&]:")],
};

// The parts that are a link when they are given an address: Base UI is handed an <a> to draw them with.
string[] links = ["Button", "Badge", "BreadcrumbLink", "Item", "SidebarMenuButton", "SidebarMenuSubButton"];

// Words a part says by itself, in the reader's language.
var spoken = new Dictionary<string, string>(StringComparer.Ordinal) { ["Loading"] = "SelectLoading", ["breadcrumb"] = "BreadcrumbNavigation", ["More"] = "BreadcrumbMore", ["pagination"] = "PaginationNavigation" };

// What takes a part's look without being written: a form whose own children are fields lays them out as shadcn's FieldGroup does.
var stands = new Dictionary<string, string>(StringComparer.Ordinal) 
{
    ["field-group"] = "form:has(> [data-slot=field])",
    // The dot of the browser's own radio is the box's ::before.
    ["radio-group-indicator-icon"] = "input[data-slot=radio-group-item]:checked::before",
};

// Parts that are components of several elements: their data-* and aria-* are pairs, not an element's steps.
string[] plain =
[
    "Field", "Input", "Textarea", "Checkbox", "Switch", "InputGroupInput", "InputGroupTextarea", "RadioGroup", "RadioGroupItem", "NativeSelect", "Tabs", "TabsList", "Table",
    "Toggle", "ToggleGroup", "ToggleGroupItem", "Slider", "InputOTP", "InputOTPSlot", "Command", "CommandInput", "CommandGroup", "CommandItem", "HoverCardContent", "ContextMenuTrigger",
    "SidebarProvider", "Sidebar", "SidebarTrigger", "SidebarInput",
    "TabsContent", "TooltipContent", "ComboboxInput", "SelectTrigger", "ScrollArea", "Progress", "Collapsible", "CollapsibleContent", "Accordion", "AccordionItem", "AccordionContent",
];

// Icon names lucide-react keeps under another name than lucide-static's file.
var iconAliases = File.ReadAllLines("scripts/shadcn/icon-aliases.txt").Where(static l => l.Length > 0 && l[0] != '#').Select(static l => l.Split(' ')).ToDictionary(static l => l[0], static l => l[1], StringComparer.Ordinal);

// Classes shadcn's CLI, not Tailwind, gives a meaning: a word for a feature the pilot leaves out, or a font hook.
string[] cliWords = ["cn-menu-target", "cn-menu-translucent", "cn-rtl-flip"];

// What tailwind-merge takes out of a part's classes because a later one says the same: read off the files shadcn's site serves.
var merged = new HashSet<(string Look, string Part, string Word)>();

// Sentences of the docs that speak of React, said for C#. The key is the original: when shadcn changes it, the run stops and shows it.
var wordings = JsonNode.Parse(File.ReadAllText("scripts/shadcn/wordings.json"))!.AsObject().ToDictionary(static w => w.Key, static w => (string)w.Value!, StringComparer.Ordinal);

// What the example being read takes from an icon package.
HashSet<string> drawnIcons = [];

// The words of a list's row that chooses nothing: in C# they are what the select says while nothing is chosen.
Dictionary<string, string> blank = [];

// What it keeps, as the properties of the component it becomes.
List<string> fields = [];

// ---- The run ----------------------------------------------------------------------------------------------------------------------

const string Snapshot = "scripts/shadcn/snapshot";
const string Kit = "src/Rask.Ui";
const string Sample = "tests/Rask.Ui.Sample";
var check = args.Contains("--check");
var stops = new List<string>();
var output = new SortedDictionary<string, string>(StringComparer.Ordinal);
var esbuild = Esbuild();
VerifySnapshot();

var styles = looks.ToDictionary(static look => look, look => Rules(File.ReadAllText($"{Snapshot}/shadcn/styles/{look}.css")));
var within = looks.ToDictionary(static look => look, look => Conditions(File.ReadAllText($"{Snapshot}/shadcn/styles/{look}.css")));
var parts = new List<Part>();
foreach (var component in components)
{
    parts.AddRange(Read(component));
}

var byName = parts.ToDictionary(static p => p.Name, StringComparer.Ordinal);
var hands = File.Exists("scripts/shadcn/hand.json") ? JsonNode.Parse(File.ReadAllText("scripts/shadcn/hand.json"))!.AsObject() : [];
var known = hand.Concat(later).ToHashSet(StringComparer.Ordinal);
foreach (var stale in known.Where(name => !byName.ContainsKey(name)))
{
    stops.Add($"{stale} has a line in the table and is no longer a part of shadcn's.");
}

CrossCheck();
CheckHands();
WriteCss();
WriteParts();
WriteLook();
WriteIcons();
var examples = WriteExamples();
WritePages();

// For prove.cs: each rule as our class, and as the classes shadcn's site would have put in the markup.
if (args is ["--yardstick", var yardstick])
{
    File.WriteAllText(yardstick, new JsonObject(parts.SelectMany(static p => p.Rules.Select(r => (p.Name, Rule: r))).DistinctBy(static p => p.Rule.Name).Select(p => KeyValuePair.Create(p.Rule.Name, (JsonNode?)new JsonObject(
        looks.Select(look => KeyValuePair.Create(look, (JsonNode?)string.Join(' ', p.Rule.Words.SelectMany(w => Expand(look, w)).Concat(within[look][p.Rule.Name].SelectMany(static c => c.Words.Select(w => $"[&{c.When.Replace(' ', '_')}]:{w}"))).Where(w => !merged.Contains((look, p.Name, w))).Select(static w => w == "cn-font-heading" ? "font-heading" : w).Select(w => InOurWords(p.Name, w)))))
            .Append(KeyValuePair.Create("ours", (JsonNode?)p.Rule.Class)))))).ToJsonString());
    return 0;
}

if (stops.Count > 0)
{
    Console.Error.WriteLine(string.Join('\n', stops.Distinct().Select(static stop => "STOP " + stop)));
    return 1;
}

// What is by hand, why, and how much of it: a table for a person.
if (args.Contains("--hands"))
{
    Console.WriteLine("| part | shadcn's file | by hand | lines | why it is not in the source |\n|---|---|---|---|---|");
    foreach (var part in parts.Where(p => hand.Contains(p.Name)))
    {
        var files = HandFiles(part.Name);
        Console.WriteLine($"| {part.Name} | ui/{part.Component}.tsx | {string.Join(", ", files.Select(Path.GetFileName))} | {files.Sum(static f => File.ReadLines(f).Count())} | {(string?)hands[part.Name]?["why"]} |");
    }

    return 0;
}

var changed = 0;
var folders = new[] { $"{Kit}/Generated", $"{Kit}/Styles/generated", $"{Sample}/Docs/Generated" };
foreach (var (path, text) in output)
{
    if (!File.Exists(path) || File.ReadAllText(path) != text)
    {
        changed++;
        Console.WriteLine((check ? "differs: " : "wrote: ") + path);
        if (!check)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }
}

foreach (var orphan in folders.Where(Directory.Exists).SelectMany(static f => Directory.EnumerateFiles(f)).Select(static f => f.Replace('\\', '/')).Where(f => !output.ContainsKey(f)))
{
    changed++;
    Console.WriteLine((check ? "not generated: " : "deleted: ") + orphan);
    if (!check)
    {
        File.Delete(orphan);
    }
}

var generated = parts.Where(p => !known.Contains(p.Name)).ToList();
Console.WriteLine($"parts: {parts.Count}, generated whole {generated.Count}, by hand over generated classes {parts.Count(p => hand.Contains(p.Name))}, classes only for now {parts.Count(p => later.Contains(p.Name))}");
Console.WriteLine($"rules: {parts.Sum(static p => p.Rules.Count)} for each look; examples: {examples.Written.Count} written, {examples.Skipped.Count} left: {string.Join("; ", examples.Skipped)}");
return check && changed > 0 ? 1 : 0;

// ---- Reading ----------------------------------------------------------------------------------------------------------------------

string Esbuild()
{
    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/typescript/esbuild");
    return (Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "esbuild", SearchOption.AllDirectories).Order(StringComparer.Ordinal).LastOrDefault() : null)
           ?? throw new FileNotFoundException("esbuild is not in ~/.rask yet: build src/Rask.Core once, which fetches and verifies it.");
}

// The part as shadcn writes it: from its name to the brace that ends it.
string Original(Part part)
{
    var text = File.ReadAllText($"{Snapshot}/shadcn/ui/{part.Component}.tsx");
    var from = text.IndexOf($"function {part.Name}(", StringComparison.Ordinal);
    return from < 0 ? text : text[from..(text.IndexOf("\n}\n", from, StringComparison.Ordinal) + 2)];
}

// The files a person wrote for a part: its own, and the one over a member.
string[] HandFiles(string part) =>
    [.. Directory.EnumerateFiles(Kit, "*.cs", SearchOption.AllDirectories).Select(static f => f.Replace('\\', '/')).Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/Generated/", StringComparison.Ordinal))
        .Where(f => Path.GetFileNameWithoutExtension(f) is { } name && (name == "Ui" + part || name == "UiBound" + part)).Order(StringComparer.Ordinal)];

// A half written by hand goes with the original it was written beside. When shadcn changes that, a person looks at both (hand.json; `-- --seen` takes the new ones).
void CheckHands()
{
    foreach (var part in parts.Where(p => hand.Contains(p.Name)))
    {
        var now = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Original(part))));
        if ((string?)hands[part.Name]?["original"] == now)
        {
            continue;
        }

        if (args.Contains("--seen"))
        {
            hands[part.Name] = new JsonObject { ["original"] = now, ["why"] = (string?)hands[part.Name]?["why"] ?? "" };
            continue;
        }

        stops.Add($"shadcn changed {part.Name} (ui/{part.Component}.tsx): look at {string.Join(", ", HandFiles(part.Name))}, then run this with -- --seen.");
    }

    foreach (var gone in hands.Select(static h => h.Key).Where(name => !hand.Contains(name)).ToList())
    {
        if (args.Contains("--seen"))
        {
            hands.Remove(gone);
        }
        else
        {
            stops.Add($"hand.json says {gone}, which nobody writes by hand any more.");
        }
    }

    if (args.Contains("--seen"))
    {
        File.WriteAllText("scripts/shadcn/hand.json", new JsonObject(hands.OrderBy(static h => h.Key, StringComparer.Ordinal).Select(static h => KeyValuePair.Create(h.Key, h.Value?.DeepClone())))
            .ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}

void VerifySnapshot()
{
    foreach (var file in JsonNode.Parse(File.ReadAllText($"{Snapshot}/snapshot.json"))!["files"]!.AsArray())
    {
        var path = $"{Snapshot}/{(string)file!["path"]!}";
        if (!File.Exists(path) || Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) != (string)file["sha256"]!)
        {
            stops.Add($"{path} is not the file the snapshot was taken with.");
        }
    }
}

// esbuild takes the types out and leaves the JSX; Acornima reads the rest.
Acornima.Ast.Module Parse(string source)
{
    using var process = Process.Start(new ProcessStartInfo(esbuild, "--jsx=preserve --loader=tsx --charset=utf8") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
    process.StandardInput.Write(source);
    process.StandardInput.Close();
    var script = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        throw new NotSupportedException("can't be read: " + process.StandardError.ReadToEnd());
    }

    return new JsxParser(new JsxParserOptions()).ParseModule(script);
}

// A component's file. What hands its props to useRender draws one element, and is read as if it were written as one.
Acornima.Ast.Module ParseUi(string source)
{
    var read = Regex.Replace(source, @"(?:return|const comp =) useRender\(\{\s*defaultTagName: ""(\w+)"",\s*props: mergeProps<""\w+"">\(\s*\{\s*className: (.*?),?\s*\},\s*props\s*\),\s*render(?:: [^\n]*)?,\s*state: \{(.*?)\},?\s*\}\)", static m =>
        $"return <{m.Groups[1].Value} {string.Join(' ', m.Groups[3].Value.Split(',').Select(static p => p.Trim()).Where(static p => p.Length > 0).Select(static p => p.Contains(':', StringComparison.Ordinal) ? p.Split(':')[1].Trim() is var said && said.StartsWith('"') ? $"data-{p.Split(':')[0]}={said}" : $"data-{p.Split(':')[0]}={{{said}}}" : $"data-{p}={{{p}}}"))} className={{{m.Groups[2].Value}}} {{...props}} />", RegexOptions.Singleline);
    if (read.Contains("useRender({", StringComparison.Ordinal))
    {
        stops.Add("useRender is written in a way that isn't known: " + Regex.Match(read, @"function (\w+)\((?:(?!function ).)*?useRender\(\{", RegexOptions.Singleline).Groups[1].Value);
    }

    return Parse(read);
}

// `size?: "default" | "sm"` of a function's props: the values a prop takes, which esbuild leaves out with the types.
static Dictionary<string, string[]> Unions(string source, string function) =>
    Regex.Matches(Regex.Match(source, $@"function {function}\(.*?\n(?=  (?:return|const) )", RegexOptions.Singleline).Value, @"(\w+)\?:\s*\|?\s*(""[\w-]+""(?:\s*\|\s*""[\w-]+"")+)")
        .ToDictionary(static m => m.Groups[1].Value, static m => Regex.Matches(m.Groups[2].Value, @"""([\w-]+)""").Select(static v => v.Groups[1].Value).ToArray(), StringComparer.Ordinal);

// `.cn-button { @apply … }`: the classes each look gives a name.
Dictionary<string, string[]> Rules(string css)
{
    var rules = Regex.Matches(css, @"\.cn-([\w-]+)\s*\{\s*@apply\s+([^;]*);\s*\}").ToDictionary(static m => m.Groups[1].Value, static m => Words(m.Groups[2].Value), StringComparer.Ordinal);
    foreach (var name in Regex.Matches(css, @"^\s*\.cn-([\w-]+)[^{\n]*\{", RegexOptions.Multiline).Select(static m => m.Groups[1].Value).Where(name => !rules.ContainsKey(name)))
    {
        rules[name] = ["?"]; // more than one @apply: a stop only when a part of the kit uses it
    }

    return rules;
}

// `.cn-card-content:has(> …) { @apply … }`: what a name is only when something holds.
ILookup<string, (string When, string[] Words)> Conditions(string css) =>
    Regex.Matches(css, @"^\s*\.cn-([\w-]+)([^\w\s{-][^{\n]*?)\s*\{\s*@apply\s+([^;]*);\s*\}", RegexOptions.Multiline).ToLookup(static m => m.Groups[1].Value, static m => (m.Groups[2].Value, Words(m.Groups[3].Value)), StringComparer.Ordinal);

static string[] Words(string classes) => classes.Split((char[])[' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);

List<Part> Read(string component)
{
    var source = File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx");
    var program = ParseUi(source);
    var variants = new Dictionary<string, Cva>(StringComparer.Ordinal);
    foreach (var declared in program.Body.SelectMany(Declarators))
    {
        if (declared is { Id: Identifier { Name: { } name }, Init: CallExpression { Callee: Identifier { Name: "cva" } } cva })
        {
            variants[name] = ReadCva(cva);
        }
    }

    var read = new List<Part>();
    foreach (var function in program.Body.Select(static node => node is ExportNamedDeclaration { Declaration: { } inner } ? inner : node).OfType<FunctionDeclaration>())
    {
        var part = ReadPart(component, function, variants);
        foreach (var (prop, values) in Unions(source, part.Name))
        {
            part.Takes[prop] = values;
        }

        if (part.Root is not null)
        {
            read.Add(part);
        }
    }

    foreach (var alias in program.Body.SelectMany(Declarators).Where(static d => d.Init is MemberExpression))
    {
        read.Add(new Part(((Identifier)alias.Id).Name, component)); // const Combobox = ComboboxPrimitive.Root
    }

    return read;

    static IEnumerable<VariableDeclarator> Declarators(Node node) => node is VariableDeclaration { Declarations: var all } ? all : [];
}

Cva ReadCva(CallExpression call)
{
    var options = (ObjectExpression)call.Arguments[1];
    var variants = (ObjectExpression)((Property)options.Properties.First(static p => Key(p) == "variants")).Value;
    var defaults = options.Properties.FirstOrDefault(static p => Key(p) == "defaultVariants") is Property { Value: ObjectExpression set }
        ? set.Properties.ToDictionary(static p => Key(p), static p => Text(((Property)p).Value)!, StringComparer.Ordinal)
        : [];
    return new Cva(Text(call.Arguments[0])!, [.. variants.Properties.Select(p => new Axis(
        Key(p), defaults.GetValueOrDefault(Key(p)),
        [.. ((ObjectExpression)((Property)p).Value).Properties.Select(static v => (Key(v), Text(((Property)v).Value)!))]))]);
}

static string Key(Node property) => property is Property p ? p.Key switch { Identifier i => i.Name, Literal l => (string)l.Value!, _ => "" } : "";

static string? Text(Node? node) => node switch
{
    Literal { Value: string text } => text,
    TemplateLiteral { Expressions.Count: 0, Quasis: [var only] } => only.Value.Cooked,
    _ => null,
};

Part ReadPart(string component, FunctionDeclaration function, Dictionary<string, Cva> variants)
{
    var part = new Part(function.Id!.Name, component);
    if (function.Params is [ObjectPattern { Properties: var properties }, ..])
    {
        foreach (var property in properties.OfType<Property>())
        {
            part.Defaults[Key(property)] = property.Value is AssignmentPattern { Right: var right } ? Text(right) : null;
        }
    }

    var elements = new List<JsxElement>();
    Walk(function.Body, elements);
    var main = elements.FirstOrDefault(static e => e.OpeningElement.Attributes.Any(static a => a is JsxSpreadAttribute { Argument: Identifier { Name: "props" } }));
    part.Root = elements.FirstOrDefault();
    part.Main = main;
    foreach (var element in elements)
    {
        ReadClasses(part, element, ReferenceEquals(element, main), variants);
        if (Attribute(element, "classNames") is ObjectExpression map)
        {
            // react-day-picker's parts by name: month_caption, range_start. One rule each.
            foreach (var entry in map.Properties.OfType<Property>())
            {
                part.Add($"{Kebab(part.Name)}-{Key(entry).Replace('_', '-')}", [.. Chosen(entry.Value, part.Defaults)], false);
            }
        }
    }

    return part;
}

static void Walk(Node node, List<JsxElement> into)
{
    if (node is JsxElement element)
    {
        into.Add(element);
    }

    foreach (var child in node.ChildNodes)
    {
        if (child is not null)
        {
            Walk(child, into);
        }
    }
}

static string Name(JsxElement element) => element.OpeningElement.Name switch
{
    JsxIdentifier i => i.Name,
    JsxMemberExpression m => ((JsxIdentifier)m.Object).Name + "." + m.Property.Name,
    _ => "?",
};

static Node? Attribute(JsxElement element, string name) =>
    element.OpeningElement.Attributes.OfType<JsxAttribute>().FirstOrDefault(a => a.Name is JsxIdentifier i && i.Name == name)?.Value is { } value
        ? value is JsxExpressionContainer { Expression: var inner } ? inner : value
        : null;

void ReadClasses(Part part, JsxElement element, bool main, Dictionary<string, Cva> variants)
{
    // input-otp draws a box around its input: the part is the box.
    if ((Attribute(element, "containerClassName") ?? Attribute(element, "className")) is not { } value)
    {
        return;
    }

    var literal = new List<string>();
    var forked = new List<Node>();
    Cva? cva = null;
    IEnumerable<Node> written = value is CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var given } ? given : [value];
    foreach (var argument in written)
    {
        switch (argument)
        {
            case Identifier { Name: "className" }: break;
            case var text when Text(text) is { } classes: literal.AddRange(Words(classes)); break;
            case CallExpression { Callee: Identifier { Name: var called } } when variants.TryGetValue(called, out var found): cva = found; break;
            case ConditionalExpression or LogicalExpression when forks.Contains(part.Name): forked.Add(argument); break;
            default:
                if (!hand.Contains(part.Name) && !later.Contains(part.Name))
                {
                    stops.Add($"{part.Name}: a className written as {argument.Type}.");
                }

                part.Written.AddRange(Strings(argument));
                break;
        }
    }

    if (cva is not null)
    {
        literal.InsertRange(0, Words(cva.Base));
    }

    if (literal.Count == 0)
    {
        return;
    }

    var own = literal.FirstOrDefault(word => word.StartsWith("cn-", StringComparison.Ordinal) && !cliWords.Contains(word) && !word.EndsWith("-logical", StringComparison.Ordinal) && word != "cn-font-heading");
    var name = own?[3..] ?? (main ? Kebab(part.Name) : Text(Attribute(element, "data-slot")) ?? $"{Kebab(part.Name)}-{Kebab(Name(element).Split('.')[^1])}");
    if (literal is ["group", "peer", ..])
    {
        name += "-frame"; // the box others look at from outside, beside the part of the same slot
    }
    else if (part.Name == "Sidebar" && Name(element) == "SheetContent")
    {
        name += "-phone";
    }

    var rule = part.Add(name, literal, main);
    if (rule.Words.Any(static w => !w.StartsWith("cn-rtl-", StringComparison.Ordinal)))
    {
        part.ClassOf[element] = rule.Class;
    }

    foreach (var fork in forked)
    {
        var (yes, no) = fork is ConditionalExpression either ? (either.Consequent, either.Alternate) : (((LogicalExpression)fork).Right, null);
        part.Add(name + "-when", Words(Text(yes)!), false);
        if (no is not null)
        {
            part.Add(name + "-else", Words(Text(no)!), false);
        }
    }

    if (cva is not null && main)
    {
        foreach (var axis in cva.Axes)
        {
            part.Axes.Add(axis with { Values = [.. axis.Values.Select(v => (v.Value, part.Add($"{name}-{axis.Name}-{v.Value}", Words(v.Classes), false).Class))] });
        }
    }
}

static IEnumerable<string> Strings(Node node) => Text(node) is { } text ? Words(text) : node.ChildNodes.Where(static c => c is not null).SelectMany(static c => Strings(c!));

// The same, one side of a condition only: the one the function's own defaults take.
static IEnumerable<string> Chosen(Node node, Dictionary<string, string?> defaults) => node switch
{
    ConditionalExpression { Test: BinaryExpression { Left: Identifier { Name: var name }, Right: var right }, Consequent: var yes, Alternate: var no } =>
        Chosen(defaults.GetValueOrDefault(name) == Text(right) ? yes : no, defaults),
    ConditionalExpression { Alternate: var no } => Chosen(no, defaults),
    _ => Text(node) is { } text ? Words(text) : node.ChildNodes.Where(static c => c is not null).SelectMany(c => Chosen(c!, defaults)),
};

static string Kebab(string name) => Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

static string Pascal(string name) => string.Concat(name.Split('-', '_').Select(static w => w.Length == 0 ? "" : char.ToUpperInvariant(w[0]) + w[1..]));

// ---- The yardstick ----------------------------------------------------------------------------------------------------------------

// Each function's classes, as this reading writes them out, are the ones shadcn's site serves for that look.
void CrossCheck()
{
    foreach (var look in looks)
    {
        foreach (var component in components)
        {
            var json = JsonNode.Parse(File.ReadAllText($"{Snapshot}/shadcn/published/{look}/{component}.json"))!;
            var served = Functions(ParseUi((string)json["files"]![0]!["content"]!), static w => w);
            var ours = Functions(ParseUi(File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx")), words => words.SelectMany(w => Expand(look, w)));
            foreach (var (name, classes) in ours)
            {
                var other = served.GetValueOrDefault(name) ?? [];
                string[] extra = [.. classes.Except(other).Order(StringComparer.Ordinal)], missing = [.. other.Except(classes).Order(StringComparer.Ordinal)];
                // shadcn's own tool writes a rule with a condition out as if it always held. The kit keeps the condition.
                missing = [.. missing.Except(within[look].SelectMany(static c => c).SelectMany(static c => c.Words))];
                if (missing.Length > 0)
                {
                    stops.Add($"not what the site serves, {look} {name}: ours only [{string.Join(' ', extra)}] theirs only [{string.Join(' ', missing)}]");
                }

                merged.UnionWith(extra.Select(word => (look, name, word)));
            }
        }
    }

    static Dictionary<string, HashSet<string>> Functions(Acornima.Ast.Module program, Func<IEnumerable<string>, IEnumerable<string>> expand)
    {
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var node in program.Body)
        {
            var inner = node is ExportNamedDeclaration { Declaration: { } declared } ? declared : node;
            if (inner is FunctionDeclaration { Id.Name: var name } function)
            {
                var elements = new List<JsxElement>();
                Walk(function.Body, elements);
                found[name] = [.. expand(elements.Select(static e => Attribute(e, "className")).Where(static c => c is not null).SelectMany(static c => Strings(c!)))];
            }
            else if (inner is VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } variable }, Init: CallExpression { Callee: Identifier { Name: "cva" } } cva }] })
            {
                found[variable] = [.. expand(Strings(cva.Arguments[0]).Concat(((ObjectExpression)cva.Arguments[1]).Properties.Where(static p => Key(p) == "variants").SelectMany(static p => Strings(((Property)p).Value))))];
            }
        }

        return found;
    }
}

IEnumerable<string> Expand(string look, string word)
{
    if (!word.StartsWith("cn-", StringComparison.Ordinal) || word is "cn-font-heading" || cliWords.Contains(word))
    {
        return [word];
    }

    if (!styles[look].TryGetValue(word[3..], out var classes))
    {
        return []; // a name this look says nothing about
    }

    if (classes is ["?"])
    {
        stops.Add($"{look}: .{word} is more than one @apply.");
    }

    return classes;
}

// ---- CSS --------------------------------------------------------------------------------------------------------------------------

void WriteCss()
{
    var theme = JsonNode.Parse(File.ReadAllText($"{Snapshot}/shadcn/neutral.json"))!["cssVarsV4"]!;
    var css = new StringBuilder(Notice("/*", " */"));
    css.Append(File.ReadAllText($"{Snapshot}/tw-animate-css/dist/tw-animate.css").Trim()).Append("\n\n");
    css.Append(File.ReadAllText($"{Snapshot}/shadcn/tailwind.css").Trim()).Append("\n\n@custom-variant dark (&:is(.dark *));\n\n@theme inline {\n");
    foreach (var (step, by) in new[] { ("sm", "0.6"), ("md", "0.8"), ("lg", "1"), ("xl", "1.4"), ("2xl", "1.8"), ("3xl", "2.2"), ("4xl", "2.6") })
    {
        css.Append(CultureInfo.InvariantCulture, $"  --radius-{step}: calc(var(--radius) * {by});\n");
    }

    foreach (var (name, _) in theme["light"]!.AsObject().Where(static v => v.Key != "radius"))
    {
        css.Append(CultureInfo.InvariantCulture, $"  --color-{name}: var(--{name});\n");
    }

    css.Append("  --font-heading: var(--font-sans);\n}\n\n@layer theme {\n");
    foreach (var (selector, values) in new[] { (":root", "light"), (".dark", "dark") })
    {
        css.Append(CultureInfo.InvariantCulture, $"  {selector} {{\n");
        foreach (var (name, value) in theme[values]!.AsObject())
        {
            css.Append(CultureInfo.InvariantCulture, $"    --{name}: {(string)value!};\n");
        }

        css.Append("  }\n");
    }

    css.Append("}\n\n@layer base {\n  * {\n    @apply border-border outline-ring/50;\n  }\n  body {\n    @apply bg-background text-foreground;\n  }\n}\n");
    output[$"{Kit}/Styles/generated/theme.css"] = css.ToString();

    foreach (var look in looks)
    {
        var plain = new StringBuilder();
        var states = new StringBuilder();
        var said = new StringBuilder();
        var last = "";
        foreach (var (part, rule, varies) in parts.SelectMany(static p => p.Rules.Select(r => (p.Name, r, p.Axes.Count > 0))))
        {
            if (part != last)
            {
                states.Append(said);
                said.Clear();
                last = part;
            }

            // One rule for one part: Tailwind then orders its classes as it orders them in shadcn's markup.
            var words = rule.Words.SelectMany(w => Expand(look, w)).Select(static w => w == "cn-font-heading" ? "font-heading" : w)
                .Where(w => !cliWords.Contains(w) && !IsMark(w) && !merged.Contains((look, part, w)))
                // `text-[0.8rem]` stands in for a `text-sm` of the part's base, line height and all: in CSS the base's would stay.
                .SelectMany(static w => w.StartsWith("text-[", StringComparison.Ordinal) ? [w, "leading-[inherit]"] : new[] { w }).ToList();
            words = [.. words.Select(w => InOurWords(part, w))];
            Rule(plain, rule.Name, words.Where(static w => !IsState(w)));
            foreach (var (when, held) in within[look][rule.Name])
            {
                states.Append(CultureInfo.InvariantCulture, $"    .ui-{rule.Name}{when} {{\n      @apply {string.Join(' ', held)};\n    }}\n");
            }

            // A variant's `focus-visible:` may not come after the base's `aria-invalid:`, as it doesn't in Tailwind's own order.
            Rule(states, rule.Name, words.Where(w => IsState(w) && (!varies || IsPointed(w))));
            Rule(said, rule.Name, words.Where(w => IsState(w) && varies && !IsPointed(w)));
        }

        states.Append(said);

        output[$"{Kit}/Styles/generated/{look}.css"] = Notice("/*", " */")
            + "/*\n  Below Tailwind's utilities, so a class at the call site wins whatever it is: Ui.Button.Class(\"w-full\"). Inside, as Tailwind\n"
            + "  orders its own: what always holds (ui-look), then what holds in a state or reaches a child (ui-states).\n*/\n"
            + "@layer components {\n  @layer ui-look, ui-states;\n\n  @layer ui-look {\n" + plain + "  }\n\n  @layer ui-states {\n" + states + "  }\n}\n";
    }

    void Rule(StringBuilder into, string name, IEnumerable<string> words)
    {
        var list = string.Join(' ', words.Distinct());
        if (list.Length > 0)
        {
            into.Append(CultureInfo.InvariantCulture, $"    .ui-{name}{(stands.TryGetValue(name, out var selector) ? ", " + selector : "")} {{\n      @apply {list};\n    }}\n");
        }
    }
}

// The state a class waits for, by the name Core or the browser gives it.
string InOurWords(string part, string word) => (says.GetValueOrDefault(part) ?? []).Aggregate(word, static (w, s) => w.Replace(s.From, s.To, StringComparison.Ordinal));

// `group/button`, `peer`: names other classes look for, no style of their own. They stay in the markup.
static bool IsMark(string word) => word is "group" or "peer" || word.StartsWith("group/", StringComparison.Ordinal) || word.StartsWith("peer/", StringComparison.Ordinal);

// Has a variant: a colon outside brackets.
static bool IsState(string word)
{
    var depth = 0;
    foreach (var letter in word)
    {
        depth += letter is '[' or '(' ? 1 : letter is ']' or ')' ? -1 : 0;
        if (letter == ':' && depth == 0)
        {
            return true;
        }
    }

    return false;
}

// Only the pointer and the keyboard: Tailwind puts them before aria-*, data-*, dark and the rest.
static bool IsPointed(string word) => word.Split(':')[..^1].All(static v => v is "hover" or "focus" or "focus-visible" or "focus-within" or "active");

static string Notice(string open, string close) =>
    $"{open} <auto-generated/> by scripts/shadcn/generate.cs from shadcn/ui (MIT, Copyright (c) 2023 shadcn); see src/Rask.Ui/NOTICES.txt.{close}\n";

// ---- C# ---------------------------------------------------------------------------------------------------------------------------

void WriteParts()
{
    foreach (var component in parts.GroupBy(static p => p.Component))
    {
        var enums = new StringBuilder();
        var types = new StringBuilder();
        foreach (var part in component.Where(p => !known.Contains(p.Name) && !nothing.Contains(p.Name)))
        {
            WritePart(part, types, enums);
        }

        foreach (var part in component.Where(p => hand.Contains(p.Name)))
        {
            Enums(part, enums);
        }

        if (types.Length + enums.Length == 0)
        {
            continue;
        }

        output[$"{Kit}/Generated/{Pascal(component.Key)}.g.cs"] = Notice("//", "") + "#nullable enable\nnamespace Rask;\n"
            + (enums.Length == 0 ? "" : "\npublic static partial class Ui\n{\n" + enums.ToString().TrimEnd('\n') + "\n}\n") + types;
    }
}

// The choices of a variant, `default` left out: a part with no step taken is shadcn's default.
void Enums(Part part, StringBuilder enums)
{
    foreach (var axis in part.Choices())
    {
        enums.Append(enums.Length == 0 ? "" : "\n").Append(CultureInfo.InvariantCulture,
            $"    /// <summary>shadcn's <c>{axis.Name}</c> of <c>{part.Name}</c>. Unset, it is <c>{axis.Default}</c>.</summary>\n    public enum {part.Name}{Pascal(axis.Name)}\n    {{\n");
        foreach (var (value, _) in axis.Values.Where(v => v.Value != axis.Default))
        {
            enums.Append(CultureInfo.InvariantCulture, $"        /// <summary><c>{value}</c></summary>\n        {Pascal(value)},\n");
        }

        enums.Append("    }\n");
    }
}

void WritePart(Part part, StringBuilder types, StringBuilder enums)
{
    var root = part.Main ?? part.Root;
    if (root is null || !ReferenceEquals(part.Main, part.Root))
    {
        stops.Add($"{part.Name} is more than one element, or holds none: give it a line in Hand.");
        return;
    }

    var element = Name(root);
    var under = byName.GetValueOrDefault(element);
    string tag;
    string? role = Text(Attribute(root, "role"));
    if (under is not null)
    {
        (tag, var inherited) = TagOf(under);
        role ??= inherited;
    }
    else if (char.IsLower(element[0]))
    {
        tag = element;
    }
    else if (element == "IconPlaceholder")
    {
        tag = "svg";
    }
    else if (tags.TryGetValue(element, out var mapped))
    {
        tag = mapped.Tag;
        role ??= mapped.Role;
    }
    else
    {
        stops.Add($"{part.Name} draws {element}, which has no line in Tags or Hand.");
        return;
    }

    Enums(part, enums);
    var isIcon = element == "IconPlaceholder";
    var isLink = links.Contains(part.Name);
    var body = new StringBuilder();
    foreach (var axis in part.Choices())
    {
        body.Append(CultureInfo.InvariantCulture, $"    /// <summary>shadcn's <c>{axis.Name}</c>; <c>{axis.Default}</c> when unset.</summary>\n    public Ui.{part.Name}{Pascal(axis.Name)}? {Pascal(axis.Name)} {{ get; set; }}\n\n");
    }

    if (part.Defaults.ContainsKey("inset"))
    {
        body.Append("    /// <summary>Whether it is indented, in line with rows that have an icon.</summary>\n    public bool? Inset { get; set; }\n\n    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)\n    {\n        if (Inset == true)\n        {\n            data[\"inset\"] = \"true\";\n        }\n    }\n\n");
    }

    if (isIcon)
    {
        body.Append(CultureInfo.InvariantCulture, $"    private protected override string Drawing => {IconDrawing(Text(Attribute(root, "lucide"))!)};\n\n");
    }
    else
    {
        body.Append(CultureInfo.InvariantCulture, $"    {(isLink ? "private protected override string PlainTag" : "/// <inheritdoc />\n    protected override string? TagName")} => \"{tag}\";\n\n");
    }

    var constants = root.OpeningElement.Attributes.OfType<JsxAttribute>().Select(static a => (Name: ((JsxIdentifier)a.Name).Name, Value: Text(a.Value is JsxExpressionContainer { Expression: var e } ? e : a.Value))).Where(static a => a.Value is not null).ToList();
    if (constants.Find(static c => c.Name == "data-slot").Value is { } slot)
    {
        body.Append(CultureInfo.InvariantCulture, $"    private protected override string Slot => \"{slot}\";\n");
    }

    if (role is not null)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? PartRole => \"{role}\";\n");
    }

    var names = constants.Where(static c => c.Name.StartsWith("aria-", StringComparison.Ordinal)).Select(c => $"(\"{c.Name[5..]}\", {Spoken(c.Value!)})").ToList();
    if (names.Count > 0)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override (string Name, string Value)[] Names => [{string.Join(", ", names)}];\n");
    }

    // data-*: a constant, a variant's value, and the orientation Base UI writes and shadcn's classes read.
    var marks = constants.Where(static c => c.Name.StartsWith("data-", StringComparison.Ordinal) && c.Name != "data-slot").Select(static c => $"(\"{c.Name[5..]}\", \"{c.Value}\")").ToList();
    if (element is "Separator" && constants.Find(static c => c.Name == "orientation").Value is { } fixedWay)
    {
        marks.Add($"(\"orientation\", \"{fixedWay}\")");
    }

    var varying = root.OpeningElement.Attributes.OfType<JsxAttribute>()
        .Select(static a => (Name: ((JsxIdentifier)a.Name).Name, Value: (a.Value as JsxExpressionContainer)?.Expression))
        .Where(static a => a.Name.StartsWith("data-", StringComparison.Ordinal) && a.Value is Identifier)
        .Select(a => (Mark: a.Name[5..], Prop: ((Identifier)a.Value!).Name)).ToList();
    if (element is "SeparatorPrimitive" or "Separator" && part.Defaults.ContainsKey("orientation"))
    {
        varying.Add(("orientation", "orientation"));
    }

    foreach (var (mark, prop) in varying)
    {
        if (part.Choices().FirstOrDefault(c => c.Name == prop) is { } axis)
        {
            marks.Add($"(\"{mark}\", {Switch(axis, static v => v)})");
        }
        else if (prop != "inset")
        {
            stops.Add($"{part.Name}: data-{mark} is {prop}, which is no variant.");
        }
    }

    if (marks.Count > 0)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override (string Name, string Value)[] Marks => [{string.Join(", ", marks)}];\n");
    }

    if (Inner(part, root) is { } inner)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    internal override Component?[]? ChildrenArray => null;\n\n    /// <inheritdoc />\n    protected override IEnumerable<Component?> RenderChildren() => {inner};\n");
    }

    var classes = string.Join(' ', new[] { under is null ? null : ClassOf(under), part.MainRule?.Class }.Where(static c => c is not null));
    if (classes.Length > 0 || part.Axes.Count > 0)
    {
        var pieces = part.Axes.Select(axis => Switch(axis, value => axis.Values.First(v => v.Value == value).Classes));
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? Look => {string.Join(" + \" \" + ", pieces.Select(static p => $"({p})").Prepend($"\"{classes}\""))};\n");
    }

    types.Append(CultureInfo.InvariantCulture, $"\n/// <summary>shadcn's <c>{part.Name}</c>: a <c>&lt;{tag}&gt;</c>.</summary>\npublic sealed partial class Ui{part.Name} : {(isIcon ? "UiDrawing" : isLink ? "UiLinkPart" : "UiPart")}\n{{\n{body}}}\n");

    string Switch(Axis axis, Func<string, string> of) =>
        $"{Pascal(axis.Name)} switch {{ {string.Join(", ", axis.Values.Where(v => v.Value != axis.Default).Select(v => $"Ui.{part.Name}{Pascal(axis.Name)}.{Pascal(v.Value)} => \"{of(v.Value)}\""))}, _ => \"{of(axis.Default!)}\" }}";
}

// What a part draws beside what is written in it: `{children ?? <Chevron />}`, or an icon after them. Null where it is only them.
string? Inner(Part part, JsxElement root)
{
    var children = root.Children.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space)).ToList();
    if (children is [] || children is [JsxExpressionContainer { Expression: Identifier { Name: "children" } }])
    {
        return null;
    }

    if (children is [JsxExpressionContainer { Expression: LogicalExpression { Left: Identifier { Name: "children" }, Right: JsxElement own } }])
    {
        return $"Children is null ? [{Fixed(part, own)}] : base.RenderChildren()";
    }

    return "[" + string.Join(", ", children.Select(child => child switch
    {
        JsxExpressionContainer { Expression: Identifier { Name: "children" } } => ".. base.RenderChildren()",
        JsxElement drawn => Fixed(part, drawn),
        JsxText { Value: var said } => Spoken(said.Trim()),
        _ => throw new NotSupportedException($"{part.Name} holds {child.Type}"),
    })) + "]";
}

string Fixed(Part part, JsxElement drawn)
{
    var name = Name(drawn);
    var start = name == "IconPlaceholder" ? "Lucide." + IconName(Text(Attribute(drawn, "lucide"))!) : "Markup." + Pascal(name);
    var slot = Text(Attribute(drawn, "data-slot"));
    var inside = Inner(part, drawn);
    return start + (part.ClassOf.TryGetValue(drawn, out var look) ? $".Class(\"{look}\")" : "") + (slot is null ? "" : $".Data(\"slot\", \"{slot}\")") + inside;
}

string Spoken(string words) => spoken.TryGetValue(words, out var key) ? $"Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.{key}, \"{words}\")" : $"\"{words}\"";

// lucide-react's name is the C# one; where lucide-static files it under another, that one.
string IconName(string name)
{
    var bare = name == "Icon" ? "Package" : name.EndsWith("Icon", StringComparison.Ordinal) ? name[..^4] : name.StartsWith("Icon", StringComparison.Ordinal) ? name[4..] : name;
    var file = iconAliases.GetValueOrDefault(bare) ?? Regex.Replace(bare, "(?<=[a-z0-9])(?=[A-Z])|(?<=[a-zA-Z])(?=[0-9])|(?<=[A-Z])(?=[A-Z][a-z])", "-").ToLowerInvariant();
    return File.Exists($"{Snapshot}/lucide-static/icons/{file}.svg") ? Pascal(file) : throw new NotSupportedException($"has no icon {name}");
}

bool HasIcon(string name) => File.Exists($"{Snapshot}/lucide-static/icons/{iconAliases.GetValueOrDefault(name) ?? Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant()}.svg");

string IconDrawing(string name) => "\"\"\"" + Paths(File.ReadAllText(Directory.EnumerateFiles($"{Snapshot}/lucide-static/icons").Single(f => Pascal(Path.GetFileNameWithoutExtension(f)) == IconName(name)))) + "\"\"\"";

static string Paths(string svg) => Regex.Replace(svg[(svg.IndexOf('>', svg.IndexOf("<svg", StringComparison.Ordinal)) + 1)..svg.LastIndexOf("</svg>", StringComparison.Ordinal)], @"\s*\n\s*", "").Replace(" />", "/>", StringComparison.Ordinal);

(string Tag, string? Role) TagOf(Part part)
{
    var element = Name(part.Main!);
    return char.IsLower(element[0]) ? (element, null) : tags.TryGetValue(element, out var mapped) ? mapped : ("div", null);
}

static string? ClassOf(Part part) => part.MainRule?.Class;

// Every class name the parts written by hand draw with.
void WriteLook()
{
    var look = new StringBuilder(Notice("//", "") + "#nullable enable\nnamespace Rask;\n\n/// <summary>The class each part of shadcn's is drawn with, by its name.</summary>\ninternal static class UiLook\n{\n");
    foreach (var rule in parts.Where(p => known.Contains(p.Name) || p.Name is "Button" or "InputGroup" or "InputGroupAddon").SelectMany(static p => p.Rules).DistinctBy(static r => r.Name))
    {
        look.Append(CultureInfo.InvariantCulture, $"    internal const string {Pascal(rule.Name)} = \"{rule.Class}\";\n");
    }

    output[$"{Kit}/Generated/UiLook.g.cs"] = look.Append("}\n").ToString();
}

void WriteIcons()
{
    var icons = new StringBuilder("// <auto-generated/> by scripts/shadcn/generate.cs from lucide-static (ISC); see src/Rask.Ui/NOTICES.txt.\n#nullable enable\nnamespace Rask;\n\n/// <summary>Lucide's icons, drawn where they stand: <c>Ui.Button[Lucide.Plus, \"New\"]</c>.</summary>\npublic static partial class Lucide\n{\n");
    foreach (var file in Directory.EnumerateFiles($"{Snapshot}/lucide-static/icons").Order(StringComparer.Ordinal))
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var svg = File.ReadAllText(file);
        icons.Append(CultureInfo.InvariantCulture, $"    /// <summary><c>{name}</c></summary>\n    public static LucideIcon {Pascal(name)} => LucideIcon.Of(\"{name}\", \"\"\"{Paths(svg)}\"\"\");\n\n");
    }

    output[$"{Kit}/Generated/Lucide.g.cs"] = icons.ToString().TrimEnd('\n') + "\n}\n";
}

// ---- Examples and docs ------------------------------------------------------------------------------------------------------------

(Dictionary<string, string> Written, List<string> Skipped) WriteExamples()
{
    var written = new Dictionary<string, string>(StringComparer.Ordinal);
    var skipped = new List<string>();
    var source = new StringBuilder(Notice("//", "") + "#nullable enable\nnamespace Parcels.Docs;\n");
    var shown = documented.SelectMany(c => Shown(File.ReadAllText($"{Snapshot}/shadcn/docs/{c}.mdx"))).ToHashSet(StringComparer.Ordinal);
    var hashes = JsonNode.Parse(File.ReadAllText("scripts/shadcn/written.json"))!.AsObject().ToDictionary(static w => w.Key, static w => (string)w.Value!, StringComparer.Ordinal);
    foreach (var name in shown.Order(StringComparer.Ordinal))
    {
        var file = $"{Snapshot}/shadcn/examples/{name}.tsx";
        if (hashes.Remove(name, out var hash))
        {
            // Written by hand, over the original it was written from.
            if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) != hash)
            {
                stops.Add($"shadcn changed {name}: look at {Sample}/Docs/Written/{Pascal(name)}Example.cs, then give written.json the new hash.");
            }

            written[name] = Regex.Replace(File.ReadAllText($"{Sample}/Docs/Written/{Pascal(name)}Example.cs"), @"\A.*?\n(?=public )", "", RegexOptions.Singleline).TrimEnd();
            continue;
        }

        try
        {
            var (before, markup) = Translate(Parse(File.ReadAllText(file)));
            written[name] = before.Count == 0 ? markup : string.Join('\n', before) + "\n\nreturn " + markup + ";";
            var body = before.Count == 0
                ? $"    protected override Component? Render() =>\n        {Indented(markup, 8)};\n"
                : $"    protected override Component? Render()\n    {{\n        {Indented(string.Join('\n', before), 8)}\n\n        return {Indented(markup, 8)};\n    }}\n";
            var kept = string.Concat(fields.Select(static f => "    " + f + "\n")) + (fields.Count > 0 ? "\n" : "");
            if (fields.Count > 0)
            {
                written[name] = string.Join('\n', fields) + "\n\n" + Regex.Replace(body, "^    ", "", RegexOptions.Multiline).TrimEnd();
            }

            source.Append(CultureInfo.InvariantCulture, $"\npublic sealed partial class {Pascal(name)}Example : Component\n{{\n{kept}{body}}}\n");
        }
        catch (NotSupportedException why)
        {
            skipped.Add($"{name} ({why.Message})");
        }
    }

    stops.AddRange(hashes.Keys.Select(static gone => $"written.json says {gone}, which no page shows any more."));
    output[$"{Sample}/Docs/Generated/Examples.g.cs"] = source.ToString();
    return (written, skipped);

    static string Indented(string code, int by) => code.Replace("\n", "\n" + new string(' ', by), StringComparison.Ordinal);
}

static IEnumerable<string> Shown(string page) => Regex.Matches(page, @"<ComponentPreview\b[^>]*?\bname=""([\w-]+)""").Select(static m => m.Groups[1].Value).Where(static n => !n.EndsWith("-rtl", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal);

// An example whose data is written beside it: the lists first, then what it returns.
(List<string> Before, string Markup) Translate(Acornima.Ast.Module program)
{
    var function = program.Body.Select(static n => n switch { ExportDefaultDeclaration e => e.Declaration, ExportNamedDeclaration { Declaration: { } d } => d, _ => (Node)n }).OfType<FunctionDeclaration>().ToList() is [var only] ? only : throw new NotSupportedException("is more than one function");
    drawnIcons = [.. program.Body.OfType<ImportDeclaration>().Where(static i => (string)i.Source.Value! is "lucide-react" or "@tabler/icons-react").SelectMany(static i => i.Specifiers).Select(static i => i.Local.Name)];
    var before = new List<string>();
    var scope = new Dictionary<string, string>(StringComparer.Ordinal);
    fields.Clear();
    blank.Clear();
    foreach (var declared in program.Body.Select(static n => n is ExportNamedDeclaration { Declaration: VariableDeclaration data } ? data : n).Concat(function.Body.Body.SkipLast(1)).Where(static n => n is not (ImportDeclaration or ExportDefaultDeclaration or ExportNamedDeclaration or FunctionDeclaration or Directive)))
    {
        if (declared is VariableDeclaration { Declarations: [{ Id: ArrayPattern { Elements: [Identifier { Name: var state }, ..] }, Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useState" } }, Arguments: [var at] } }] })
        {
            // const [open, setOpen] = React.useState(false): what the control binds to.
            foreach (var (key, begins) in at is ObjectExpression { Properties: var several } ? several.Select(p => (state + "." + Key(p), ((Property)p).Value)) : [(state, at)])
            {
                // A property: that is what binds. One called as a tag is would hide it.
                var field = string.Concat(key.Split('.').Select(Pascal)) is "Label" ? "ChosenLabel" : string.Concat(key.Split('.').Select(Pascal));
                fields.Add($"private {(begins is BooleanLiteral ? "bool" : Text(begins) is not null ? "string" : throw new NotSupportedException("has logic"))} {field} {{ get; set; }}{(begins is BooleanLiteral { Value: false } ? "" : $" = {Value(begins, scope)};")}");
                scope[key] = field;
            }

            continue;
        }

        if (declared is VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } word }, Init: { } text }] } && Text(text) is not null)
        {
            scope[word] = Value(text, scope);
            continue;
        }

        if (declared is VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } anchor }, Init: CallExpression { Callee: Identifier { Name: "useComboboxAnchor" } } }] })
        {
            scope[anchor] = ""; // the list hangs from its own box
            continue;
        }

        if (declared is VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } rowsOf }, Init: ArrayExpression { Elements: [ObjectExpression first, ..] rows } }] } && Blank(first) is { } nothingChosen)
        {
            blank[rowsOf] = nothingChosen;
            if (rows.Any(static r => r is SpreadElement))
            {
                scope[rowsOf] = rowsOf; // only handed to the select, which reads the items written in it
                continue;
            }
        }

        if (declared is not VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: { } data }] } || Listed(data) is not { } list)
        {
            throw new NotSupportedException("has logic");
        }

        before.Add((list.StartsWith('[') ? $"string[] {name} = {list}" : $"var {name} = {list}") + ";");
        scope[name] = name;
    }

    return function.Body.Body.LastOrDefault() is ReturnStatement { Argument: JsxElementOrFragment returned } ? (before, Whole(returned, 0, scope)) : throw new NotSupportedException("returns no element");
}

// { label: "Select a fruit", value: null }: the words, else null.
static string? Blank(Node? row) => row is ObjectExpression { Properties: var said } && said.Any(static p => Key(p) == "value" && ((Property)p).Value is NullLiteral) ? Text(((Property)said.First(static p => Key(p) == "label")).Value) : null;

// [ "a", "b" ], [ { label: "A", value: "a" } ] and Array.from({ length: 50 }).map((_, i, a) => …)
string? Listed(Node data)
{
    switch (data)
    {
        case ArrayExpression { Elements: var all } when all.All(static e => Text(e) is not null):
            return "[" + string.Join(", ", all.Select(static e => Said(Text(e)!))) + "]";
        case ArrayExpression { Elements: var all } when all.All(static e => e is ObjectExpression):
            var rows = all.Where(static e => Blank(e) is null).Select(static e => ((ObjectExpression)e!).Properties.ToDictionary(static p => Key(p), static p => ((Property)p).Value, StringComparer.Ordinal)).ToList();
            var keys = rows.SelectMany(static r => r.Keys).Distinct(StringComparer.Ordinal).ToList();
            return "new[]\n{\n" + string.Concat(rows.Select(row => "    new { " + string.Join(", ", keys.Select(key => $"{Pascal(key)} = {(row.TryGetValue(key, out var value) ? Held(value) : rows.Exists(r => r.GetValueOrDefault(key) is BooleanLiteral) ? "false" : "\"\"")}")) + " },\n")) + "}";
        case CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Array" } }, Arguments: [ObjectExpression { Properties: [Property { Value: NumericLiteral { Raw: var count } }] }] } }, Arguments: [ArrowFunctionExpression { Params: var given, Body: var made }] }:
            var scope = new Dictionary<string, string>(StringComparer.Ordinal);
            if (given.Count > 1)
            {
                scope[((Identifier)given[1]).Name] = "i";
            }

            if (given.Count > 2)
            {
                scope[((Identifier)given[2]).Name + ".length"] = count;
            }

            return $"Enumerable.Range(0, {count}).Select(i => {Value(made, scope)}).ToArray()";
        default:
            return null;
    }

    string Held(Node value) => value switch
    {
        BooleanLiteral or NumericLiteral => ((Literal)value).Raw,
        ArrayExpression => Listed(value) is { } inner ? inner.StartsWith('[') ? "new[] { " + inner[1..^1] + " }" : inner.Replace("\n", "\n    ", StringComparison.Ordinal) : throw new NotSupportedException("has lists in its list"),
        _ => Text(value) is { } text ? Said(Picture(text)) : throw new NotSupportedException("has a list of more than words"),
    };
}

// A picture from another address isn't copied and isn't asked for: ours stands in.
static string Picture(string address) => Regex.Match(address, @"\Ahttps://(github\.com/[\w-]+\.png|images\.unsplash\.com|avatar\.vercel\.sh)") is { Success: true } from ? from.Value.Contains("unsplash", StringComparison.Ordinal) ? "/img/picture.svg" : "/img/person.svg" : address;

static string Said(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "\"";

// A value of an example: words, a number, a name the list gives, and words with either in them.
string Value(Node node, Dictionary<string, string> scope) => node switch
{
    _ when Text(node) is { } text => Said(text),
    NumericLiteral or BooleanLiteral => ((Literal)node).Raw,
    Identifier { Name: var name } when scope.TryGetValue(name, out var held) => held,
    MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member } } when scope.TryGetValue(of + "." + member, out var known) => known,
    MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member }, Computed: false } when scope.TryGetValue(of, out var row) => $"{row}.{Pascal(member)}",
    MemberExpression { Object: Identifier { Name: var array }, Property: NumericLiteral { Raw: var at }, Computed: true } when scope.TryGetValue(array, out var several) => $"{several}[{at}]",
    BinaryExpression { Left: var left, Right: var right } sum when Sign(sum) is { } sign => $"{Value(left, scope)} {sign} {Value(right, scope)}",
    NonUpdateUnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral { Raw: var minus } } => "-" + minus,
    CallExpression { Callee: MemberExpression { Object: var whole, Property: Identifier { Name: "slice" } }, Arguments: [NumericLiteral { Raw: "0" }, NumericLiteral { Raw: var few }] } => $"{Value(whole, scope)}.Take({few})",
    TemplateLiteral { Quasis: var words, Expressions: var given } => "$\"" + string.Concat(words.Select((w, i) => w.Value.Cooked!.Replace("\"", "\\\"", StringComparison.Ordinal).Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal) + (i < given.Count ? "{" + Value(given[i], scope) + "}" : ""))) + "\"",
    CallExpression { Callee: MemberExpression { Object: var of, Property: Identifier { Name: "charAt" } }, Arguments: [NumericLiteral { Raw: "0" }] } => $"{Value(of, scope)}[..1]",
    CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var all } when all.All(static a => Text(a) is not null) => Said(string.Join(' ', all.Select(static a => Text(a)))),
    _ => throw new NotSupportedException("holds " + node.Type),
};

static string? Sign(BinaryExpression sum) => sum.Operator switch { Operator.Addition => "+", Operator.Subtraction => "-", Operator.Division => "/", Operator.StrictEquality => "==", Operator.StrictInequality => "!=", _ => null };

// An element, or several without one around them.
string Whole(JsxElementOrFragment drawn, int indent, Dictionary<string, string> scope) => drawn switch
{
    JsxFragment { Children: var several } when several.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space)).ToList() is [JsxElement only] => Markup(only, indent, scope),
    JsxFragment { Children: var several } => "(Component)(" + Inside(several, "(Component)(", indent, scope) + ")",
    _ => Markup((JsxElement)drawn, indent, scope),
};

string Markup(JsxElement element, int indent, Dictionary<string, string>? names = null, IEnumerable<JsxNode>? more = null, NodeList<JsxNode>? inside = null)
{
    var scope = names ?? new Dictionary<string, string>(StringComparer.Ordinal);
    var name = Name(element);
    var attributes = element.OpeningElement.Attributes.Concat(more ?? []).ToList();
    var written = inside ?? element.Children;
    if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "items" }) is { Value: JsxExpressionContainer { Expression: Identifier or MemberExpression } offered } items)
    {
        // items={frameworks}, and a list drawn by {(item) => …}: in C# the list is where its rows are drawn.
        scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#items"] = Value(offered.Expression, scope) };
        attributes.Remove(items);
        if (offered.Expression is Identifier { Name: var list } && blank.TryGetValue(list, out var none))
        {
            scope["#blank"] = none;
        }
    }

    if (name == "InputOTPSlot")
    {
        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "index" } }); // where it stands says it
    }

    if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "render" }) is { Value: JsxExpressionContainer { Expression: JsxElement drawn } } render)
    {
        attributes.Remove(render);
        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "nativeButton" } });

        if (links.Contains(name) && Name(drawn) is "a" or "Link")
        {
            attributes.AddRange(drawn.OpeningElement.Attributes); // an address makes it a link
        }
        else if (name.EndsWith("Trigger", StringComparison.Ordinal) || name.EndsWith("Close", StringComparison.Ordinal))
        {
            // What opens is the button written in it, drawn as it is.
            var own = attributes.OfType<JsxAttribute>().Where(static a => a.Name is JsxIdentifier { Name: "delay" or "closeDelay" }).ToList(); // what the trigger waits is no button's
            attributes.RemoveAll(own.Contains);
            var trigger = $"Ui.{name}" + string.Concat(own.Select(a => Step(name, a, scope)));
            var button = Markup(drawn, indent, scope, attributes, drawn.Children.Count > 0 ? drawn.Children : written);
            return button.Contains('\n', StringComparison.Ordinal) ? $"{trigger}[\n{new string(' ', indent + 4)}{button.Replace("\n", "\n    ", StringComparison.Ordinal)}\n{new string(' ', indent)}]" : $"{trigger}[{button}]";
        }
        else
        {
            throw new NotSupportedException($"{name} is drawn as {Name(drawn)}");
        }
    }

    var chain = new StringBuilder();
    if (name == "a" && Attribute(element, "className") is CallExpression { Callee: Identifier { Name: "buttonVariants" }, Arguments: [ObjectExpression look] })
    {
        // A link that looks like a button: Rask's button is one when it is given an address.
        chain.Append("Ui.Button").Append(string.Concat(look.Properties.Select(static p => "." + Pascal(Text(((Property)p).Value)!))));
        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "className" } });
        name = "Button";
    }
    else if (byName.ContainsKey(name) && !later.Contains(name) && !drawnIcons.Contains(name))
    {
        chain.Append("Ui.").Append(name);
    }
    else if (name == "React.Fragment")
    {
        return "(Component)(" + Inside(written, "(Component)(", indent, scope) + ")"; // its key is React's: a row of these has no element to key
    }
    else if (name.EndsWith("Icon", StringComparison.Ordinal) || Regex.IsMatch(name, "^Icon[A-Z]") || drawnIcons.Contains(name))
    {
        chain.Append("Lucide.").Append(IconName(name));
    }
    else if (char.IsUpper(name[0]) && name is not ("Link" or "Image") && HasIcon(name))
    {
        chain.Append("Lucide.").Append(IconName(name)); // a block of the text imports nothing
    }
    else if (name == "Link")
    {
        (name, _) = ("a", chain.Append('A'));
    }
    else if (name == "Image")
    {
        (name, _) = ("img", chain.Append("Img"));
    }
    else if (char.IsLower(name[0]))
    {
        chain.Append(name == "form" ? throw new NotSupportedException("a form of Rask has a model") : Pascal(name));
    }
    else
    {
        throw new NotSupportedException("needs " + name);
    }

    if (name == "ComboboxValue" && written.Any(static c => c is JsxExpressionContainer { Expression: ArrowFunctionExpression }))
    {
        throw new NotSupportedException("draws what is chosen by itself");
    }

    if (name is "SelectValue" or "ComboboxValue" && scope.TryGetValue("#blank", out var unchosen))
    {
        chain.Append($".Placeholder({Said(unchosen)})");
    }

    // value={x} onValueChange={setX}: a binding.
    var hears = attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "onOpenChange" or "onValueChange" or "onCheckedChange" });
    if (hears is not null && attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "open" or "value" or "checked" }) is { Value: JsxExpressionContainer { Expression: var kept } } holds
        && Value(kept is LogicalExpression { Left: var plainly } ? plainly : kept, scope) is var field && fields.Exists(f => f.Contains($" {field} {{", StringComparison.Ordinal)))
    {
        chain.Append($".Bind(() => {field})");
        attributes.RemoveAll(a => ReferenceEquals(a, hears) || ReferenceEquals(a, holds));
    }

    // A row's key first, as Rask reads it; what an assistive or a data attribute says last.
    foreach (var attribute in attributes.OrderBy(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } ? n == "key" ? 0 : n is "value" or "defaultValue" ? 1 : n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal) ? 3 : 2 : 2))
    {
        chain.Append(attribute is JsxAttribute said ? Step(name, said, scope) : throw new NotSupportedException("spreads props"));
    }

    return chain + Inside(written, chain.ToString(), indent, scope);
}

string Inside(IEnumerable<Node> written, string chain, int indent, Dictionary<string, string> scope)
{
    var children = written.SelectMany(child => child is JsxElement wrapper && nothing.Contains(Name(wrapper)) ? wrapper.Children.Cast<Node>() : new[] { child }).Select(child => Child(child, indent + 4, scope)).Where(static c => c is not null).ToList();
    if (children.Count == 0)
    {
        return "";
    }

    var flat = string.Join(", ", children);
    var oneLine = children.TrueForAll(static c => !c!.Contains('\n', StringComparison.Ordinal)) && flat.Length + chain.Length + indent < 130 && children.Count <= 3 && !children.Exists(static c => c!.Contains('[', StringComparison.Ordinal));
    var pad = new string(' ', indent + 4);
    return oneLine ? $"[{flat}]" : $"[\n{pad}{string.Join(",\n" + pad, children)}\n{new string(' ', indent)}]";
}

string Step(string element, JsxAttribute attribute, Dictionary<string, string> scope)
{
    var name = ((JsxIdentifier)attribute.Name).Name;
    var value = attribute.Value is JsxExpressionContainer { Expression: var inner } ? inner : attribute.Value;
    if (element == "InputOTP" && name == "pattern" && value is Identifier { Name: var made })
    {
        return made switch { "REGEXP_ONLY_DIGITS" => ".Digits", "REGEXP_ONLY_CHARS" => ".Chars", _ => ".DigitsAndChars" };
    }

    if (name == "defaultValue" && value is ArrayExpression { Elements: var several })
    {
        return $".Value({string.Join(", ", several.Select(e => Value(e!, scope)))})";
    }

    if (name == "style" && value is ObjectExpression { Properties: var rules } && rules.All(static r => Text(((Property)r).Value) is not null))
    {
        return $".Style({Said(string.Join(';', rules.Select(static r => $"{(Key(r).StartsWith("--", StringComparison.Ordinal) ? Key(r) : Kebab(Key(r)))}:{Text(((Property)r).Value)}")))})";
    }

    var text = Text(value) ?? value switch { null => "true", NumericLiteral n => n.Raw, BooleanLiteral b => b.Raw, _ => null };
    var given = value is null ? "true" : Value(value, scope);
    var quoted = text is null ? given : Said(text);
    var isPlain = plain.Contains(element);
    if (text is null && name is "variant" or "size" or "orientation" or "side" or "align" or "type")
    {
        throw new NotSupportedException($"{name} is an expression");
    }

    return name switch
    {
        "autoHighlight" when element == "Combobox" => "", // the first row always is
        "anchor" or "ref" when given.Length == 0 => "",
        "showClear" or "showTrigger" or "showRemove" => text == "true" ? $".{Pascal(name)}()" : $".{Pascal(name)}(false)",
        "delay" or "closeDelay" or "spacing" => $".{Pascal(name)}({given})",
        "step" when element == "Slider" => $".Step({given})",
        "pressed" or "defaultPressed" => text == "true" ? ".Pressed()" : text == "false" ? ".Pressed(false)" : $".Pressed({given})",
        "heading" => $".Heading({quoted})",
        "alignItemWithTrigger" => text == "true" ? "" : $".AlignItemWithTrigger({given})",
        "key" => $".Key({given})",
        "className" => $".Class({quoted})",
        "variant" or "size" or "orientation" when byName.GetValueOrDefault(element)?.Choices().FirstOrDefault(a => a.Name == name)?.Default == text => "",
        "variant" or "size" or "orientation" when byName.GetValueOrDefault(element)?.Defaults.GetValueOrDefault(name) == text => "",
        "variant" or "size" or "orientation" => "." + Pascal(text!),
        "align" when byName.GetValueOrDefault(element)?.Choices().FirstOrDefault(static a => a.Name == "align") is { } axis => axis.Default == text ? "" : "." + Pascal(text!),
        "align" when element.EndsWith("Content", StringComparison.Ordinal) => $".Align(Ui.Align.{Pascal(text!)})",
        "sideOffset" or "alignOffset" => $".{Pascal(name)}({(value is NonUpdateUnaryExpression ? Value(value, scope) : given)})",
        "side" when element is "Sidebar" => text == "left" ? "" : "." + Pascal(text!),
        "collapsible" => text == "offcanvas" ? "" : $".Collapsible(Ui.{element}Collapsible.{Pascal(text!)})",
        "tooltip" => $".Tooltip({quoted})",
        "showOnHover" or "showIcon" => $".{Pascal(name)}()",
        "side" when element is "SheetContent" => text == "right" ? "" : "." + Pascal(text!),
        "side" when element.EndsWith("Content", StringComparison.Ordinal) => $".Side(Ui.Side.{Pascal(text!)})",
        "htmlFor" => $".For({quoted})",
        "src" => $".Src({(text is null ? given : Said(Picture(text)))})",
        "id" or "placeholder" or "href" or "alt" or "title" or "name" or "label" => $".{Pascal(name)}({quoted})",
        "fill" => ".Style(\"position:absolute;inset:0;width:100%;height:100%\")", // what next/image says of it
        "target" => $".Target({quoted})",
        "rel" when links.Contains(element) => "", // a link to a new window says it by itself
        "width" or "height" or "colSpan" or "ratio" or "min" or "max" or "maxLength" => $".{Pascal(name)}({(value is BinaryExpression { Operator: Operator.Division } ratio ? $"{Value(ratio.Left, scope)} / {Value(ratio.Right, scope)}.0" : given)})",
        "multiple" or "inset" or "isActive" or "showCloseButton" or "checked" or "defaultOpen" when text is "true" or "false" => text == "true" ? $".{(name == "defaultOpen" ? "Open" : Pascal(name))}()" : $".{Pascal(name)}(false)",
        "value" or "defaultValue" => $".Value({(value is NumericLiteral ? given : quoted)})",
        "type" when element is "Button" or "InputGroupButton" => text == "button" ? "" : "." + Pascal(text!),
        "type" when element is "Input" or "InputGroupInput" && inputTypes.TryGetValue(text!, out var type) => $".Type(InputType.{type})",
        "defaultChecked" when element is not ("Checkbox" or "Switch") => "", // shadcn's slip: a label has none
        "disabled" or "required" or "defaultChecked" or "readOnly" => text == "true" ? "." + (name == "defaultChecked" ? "Checked" : Pascal(name)) + "()" : text == "false" ? "" : text is null && name != "defaultChecked" ? $".{Pascal(name)}({given})" : throw new NotSupportedException($"{name} is an expression"),
        "rows" => $".Rows({text})",
        "autoComplete" => $".Autocomplete({quoted})",
        "role" => $".Role({quoted})",
        _ when name.StartsWith("aria-", StringComparison.Ordinal) => isPlain ? $".Aria((\"{name[5..]}\", {quoted}))" : $".Aria(\"{name[5..]}\", {quoted})",
        "data-icon" => "", // the button marks its icons by where they stand
        _ when name.StartsWith("data-", StringComparison.Ordinal) => isPlain ? $".Data((\"{name[5..]}\", {quoted}))" : $".Data(\"{name[5..]}\", {quoted})",
        _ => throw new NotSupportedException($"{element} takes {name}"),
    };
}

string? Child(Node child, int indent, Dictionary<string, string> scope)
{
    switch (child)
    {
        case JsxText { Value: var raw }:
            // JSX's own rule: a line break and the spaces around it are nothing.
            var cut = raw.Split('\n');
            var text = string.Join(' ', cut.Select((line, i) => i == 0 && cut.Length == 1 ? line : i == 0 ? line.TrimEnd() : i == cut.Length - 1 ? line.TrimStart() : line.Trim()).Where(static l => l.Length > 0));
            return text.Length == 0 ? null : Said(System.Net.WebUtility.HtmlDecode(text));
        case JsxExpressionContainer { Expression: JsxEmptyExpression }:
            return null;
        case JsxExpressionContainer { Expression: ArrowFunctionExpression { Params: var drawnBy, Body: JsxElementOrFragment line } } when scope.TryGetValue("#items", out var lines):
            var one = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [((Identifier)drawnBy[0]).Name] = ((Identifier)drawnBy[0]).Name };
            var each = ((Identifier)drawnBy[0]).Name;
            if (drawnBy.Count > 1)
            {
                one[((Identifier)drawnBy[1]).Name] = "i";
                each = $"({each}, i)";
            }

            return $"{lines}.Select({each} => {Whole(line, indent, one)})";
        case JsxExpressionContainer { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: var list }, Arguments: [ArrowFunctionExpression { Params: var given, Body: JsxElementOrFragment row }] } }:
            var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal);
            string of;
            if (list is CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Array" } }, Arguments: [ObjectExpression { Properties: [Property { Value: NumericLiteral { Raw: var count } }] }] })
            {
                // Array.from({ length: 10 }).map((_, i) => …)
                inner[given.Count > 1 ? ((Identifier)given[1]).Name : "_"] = "i";
                return $"Enumerable.Range(0, {count}).Select(i => {Whole(row, indent, inner)})";
            }

            of = list is ArrayExpression ? Listed(list) is { } own ? own.StartsWith('[') ? "new[] { " + own[1..^1] + " }" : own : throw new NotSupportedException("has a list of more than words") : Value(list, scope);
            string item = "item";
            if (given[0] is Identifier { Name: var called })
            {
                inner[called] = item = called;
            }
            else
            {
                foreach (var property in ((ObjectPattern)given[0]).Properties)
                {
                    inner[Key(property)] = "item." + Pascal(Key(property));
                }
            }

            if (given.Count > 1)
            {
                inner[((Identifier)given[1]).Name] = "i";
                item = $"({item}, i)";
            }

            return $"{of}.Select({item} => {Whole(row, indent, inner)})";
        case JsxExpressionContainer { Expression: LogicalExpression { Operator: Operator.LogicalAnd, Left: var when, Right: JsxElementOrFragment shown } }:
            return $"{Value(when, scope)} ? {Whole(shown, indent, scope)} : null";
        case JsxExpressionContainer { Expression: ConditionalExpression { Test: var which, Consequent: JsxElement yes, Alternate: JsxElement no } }:
            return $"{Value(which, scope)} ? {Markup(yes, indent, scope)} : {Markup(no, indent, scope)}";
        case JsxExpressionContainer { Expression: var said }:
            var words = Value(said, scope);
            return said is BinaryExpression ? $"$\"{{{words}}}\"" : words;
        case JsxElementOrFragment element:
            return Whole(element, indent, scope);
        default:
            throw new NotSupportedException("holds an expression");
    }
}

// shadcn's docs page, its text and its order kept: what is about installing it is left out, and a sentence about React is the table's.
void WritePages()
{
    var used = new HashSet<string>(StringComparer.Ordinal);
    foreach (var component in documented)
    {
        var text = File.ReadAllText($"{Snapshot}/shadcn/docs/{component}.mdx");
        var front = Regex.Match(text, @"\A---\n(.*?)\n---\n", RegexOptions.Singleline);
        var title = Regex.Match(front.Value, @"^title: (.*)$", RegexOptions.Multiline).Groups[1].Value;
        var description = Regex.Match(front.Value, @"^description: (.*)$", RegexOptions.Multiline).Groups[1].Value;
        var page = new StringBuilder(Notice("//", "") + $"#nullable enable\nnamespace Parcels.Docs;\n\n[Route(\"/docs/{component}\")]\npublic sealed partial class {Pascal(component)}Page : Component\n{{\n    protected override Component? Render() => DocPage.Title({Quote(title)}).Description({Quote(Say(description))})[\n");
        var views = new StringBuilder();
        // The Persian calendar is another package of React's; a DateOnly is a day of the Gregorian one.
        string[] left = ["Installation", "RTL", "Cursor", "Changelog", "Next.js", "Upgrade Guide", "Persian / Hijri / Jalali Calendar"];
        var under = int.MaxValue;
        foreach (var section in Regex.Split(text[front.Length..], @"^(?=##+ )", RegexOptions.Multiline))
        {
            var heading = Regex.Match(section, @"\A(##+) (.*)\n");
            var depth = heading.Groups[1].Length;
            if (heading.Success && depth <= under)
            {
                under = int.MaxValue;
            }

            if (left.Contains(heading.Groups[2].Value))
            {
                under = Math.Min(under, depth);
            }

            if (heading.Success && depth >= under)
            {
                continue; // and what stands under it
            }

            if (heading.Success)
            {
                page.Append(CultureInfo.InvariantCulture, $"        H2[{Quote(heading.Groups[2].Value)}],\n");
            }

            foreach (var block in Regex.Split(section[heading.Length..], @"\n\s*\n(?=(?:(?:(?!```)[\s\S])*```(?:(?!```)[\s\S])*```)*(?:(?!```)[\s\S])*\z)").Select(static b => b.Trim()).Where(static b => b.Length > 0))
            {
                var preview = Regex.Match(Regex.Replace(block, @"\A<figure[^>]*>\s*|\s*<figcaption.*\z", "", RegexOptions.Singleline), @"\A<ComponentPreview\b[^>]*?\bname=""([\w-]+)""[^>]*/>\z", RegexOptions.Singleline);
                if (preview.Success)
                {
                    var name = preview.Groups[1].Value;
                    // A block fills a window of its own, as on shadcn's site: a page of the example alone, shown in a frame.
                    var isBlock = Regex.IsMatch(block, @"\btype=""block""");
                    if (isBlock)
                    {
                        views.Append(CultureInfo.InvariantCulture, $"\n[Route(\"/view/{name}\")]\npublic sealed partial class {Pascal(name)}View : Component\n{{\n    protected override Component? Render() => {Pascal(name)}Example;\n}}\n");
                    }

                    page.Append(examples.Written.TryGetValue(name, out var code)
                        ? $"        {(isBlock ? "DocBlock" : "DocExample")}.Name(\"{name}\").Code(\"\"\"\"\n{code}\n\"\"\"\"){(isBlock ? "" : $"[{Pascal(name)}Example]")},\n"
                        : $"        DocMissing.Name(\"{name}\"),\n");
                    continue;
                }

                if (Regex.IsMatch(block, @"\A(?:For more information|See the \[Base UI)[^\n]*\(https://base-ui\.com[^\n]*\z"))
                {
                    continue; // where the props of Base UI's own piece are described
                }

                if (block.StartsWith("```tsx", StringComparison.Ordinal) && Regex.Replace(block, @"\A```tsx[^\n]*|^import (?:[^;`]*?) from ""[^""]*""|^import ""[^""]*""|^""use client""|```\z", "", RegexOptions.Multiline).Trim().Length == 0)
                {
                    continue; // nothing to import: Ui is there
                }

                if (block.StartsWith("```", StringComparison.Ordinal))
                {
                    var code = Regex.Replace(block, @"\A```\w*[^\n]*\n|\n```\z", "");
                    var language = Regex.Match(block, @"\A```(\w*)").Groups[1].Value;
                    page.Append(CultureInfo.InvariantCulture, $"        DocCode.Code(\"\"\"\"\n{(language == "tsx" ? Said("```tsx\n" + code + "\n```") ?? Translated(code) : code)}\n\"\"\"\"),\n");
                }
                else if (block.StartsWith('|') && !block.Split('\n')[0].Contains("Default", StringComparison.Ordinal))
                {
                    // Any other table: its rows as they are written, the headings first.
                    var rows = Say(block).Split('\n').Where(static (_, i) => i != 1).Select(static row => string.Join(", ", Regex.Split(row.Trim().Trim('|'), @"(?<!\\)\|").Select(static c => Quote(c.Trim().Replace("`", "", StringComparison.Ordinal)))));
                    page.Append(CultureInfo.InvariantCulture, $"        DocGrid.Rows([{string.Join(", ", rows.Select(static row => $"[{row}]"))}]),\n");
                }
                else if (block.StartsWith("| Prop", StringComparison.Ordinal))
                {
                    page.Append(CultureInfo.InvariantCulture, $"        DocTable.Rows([{string.Join(", ", Steps(block))}]),\n");
                }
                else if (Say(block) is { Length: > 0 } words) // a sentence with no words of ours is about React alone
                {
                    page.Append(CultureInfo.InvariantCulture, $"        DocText.Text({Quote(words)}),\n");
                }
            }
        }

        output[$"{Sample}/Docs/Generated/{Pascal(component)}Page.g.cs"] = page.ToString().TrimEnd('\n').TrimEnd(',') + "\n    ];\n}\n" + views;
    }

    stops.AddRange(wordings.Keys.Where(key => !used.Contains(key)).Select(static key => "wordings.json says a sentence shadcn no longer does: " + key));

    static string Quote(string text) => text.Contains('\n', StringComparison.Ordinal) ? "\"\"\"\"\n" + text + "\n\"\"\"\"" : "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    static string Line(string sentence) => new JsonObject { [sentence] = "" }.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    string? Said(string sentence)
    {
        if (!wordings.TryGetValue(sentence, out var said))
        {
            return null;
        }

        used.Add(sentence);
        return said;
    }

    string Say(string sentence)
    {
        if (Said(sentence) is { } said)
        {
            return said;
        }

        // By rule: a callout is its text, a link goes to our page or is its words, orientation="horizontal" is .Horizontal.
        var plain = Regex.Replace(sentence, @"</?Callout[^>]*>", "").Trim();
        plain = Regex.Replace(plain, @"\[([^\]]+)\]\(/docs/components/(?:base/)?([\w-]+)\)", m => documented.Contains(m.Groups[2].Value) ? $"[{m.Groups[1].Value}](/docs/{m.Groups[2].Value})" : m.Groups[1].Value);
        plain = Regex.Replace(plain, @"(?:the )?`(?:variant|size|orientation|align|side)=""([\w-]+)""`(?: prop)?", static m => $"`.{Pascal(m.Groups[1].Value)}`");
        plain = Regex.Replace(plain, @"(?:the )?`(\w+)=\{([^}]*)\}`(?: prop)?", static m => $"`.{Pascal(m.Groups[1].Value)}({m.Groups[2].Value})`");
        plain = Regex.Replace(plain, @"[Tt]he `(disabled|open|multiple|size|variant|align|side|orientation|checked|value)` prop", static m => $"`{Pascal(m.Groups[1].Value)}`");
        plain = Regex.Replace(plain, @"`<([A-Z]\w+)(?: /)?>`", static m => $"`{m.Groups[1].Value}`");
        plain = Regex.Replace(plain, @"\n[ \t]+(?=\w)", "\n");
        if (Regex.IsMatch(plain, @"<[A-Z]|`[^`]*[=<{][^`]*`|\bprops?\b|React|react-|\buse[A-Z]\w+|\.tsx|[Hh]ydrat|className|npx|/docs/(?!(?:" + string.Join('|', documented) + @")\))"))
        {
            stops.Add("a sentence about React with no line in wordings.json: " + Line(sentence));
        }

        return plain;
    }

    // A block of JSX in the text goes the way an example does.
    string Translated(string code)
    {
        try
        {
            var bare = Regex.Replace(code, @"^import (?:[^;`]*?) from ""[^""]*""\n|^;(?=<)", "", RegexOptions.Multiline);
            return Parse("(<div>" + bare + "\n</div>)").Body is [ExpressionStatement { Expression: JsxElement { Children: var several } }]
                ? string.Join(",\n", several.Select(child => Child(child, 0, new Dictionary<string, string>(StringComparer.Ordinal))).Where(static c => c is not null))
                : throw new NotSupportedException("is no markup");
        }
        catch (NotSupportedException why)
        {
            stops.Add($"a block of JSX ({why.Message}) with no line in wordings.json: " + Line("```tsx\n" + code + "\n```"));
            return code;
        }
    }

    // | `variant` | `"default" \| "outline"` | `"default"` | is the steps .Outline …; what takes a React value has no row.
    static IEnumerable<string> Steps(string table)
    {
        foreach (var row in table.Split('\n').Skip(2))
        {
            var cells = Regex.Split(row.Trim().Trim('|'), @"(?<!\\)\|").Select(static c => c.Trim().Trim('`')).ToArray();
            var values = Regex.Matches(cells[1], @"""([\w-]+)""").Select(static m => m.Groups[1].Value).ToArray();
            var preset = cells[2].Trim('"');
            if (values.Length > 0)
            {
                yield return $"(\"{Pascal(cells[0])}\", \"{string.Join(' ', values.Where(v => v != preset).Select(static v => "." + Pascal(v)))}\", \"{preset}\")";
            }
            else if (cells[0] == "className")
            {
                yield return "(\"Class\", \".Class(\\\"…\\\")\", \"\")";
            }
        }
    }
}

// ---- What is read -----------------------------------------------------------------------------------------------------------------

sealed record Axis(string Name, string? Default, (string Value, string Classes)[] Values);

sealed record Cva(string Base, Axis[] Axes);

sealed class ClassRule(string name, IReadOnlyList<string> words)
{
    public string Name { get; } = name;
    public IReadOnlyList<string> Words { get; } = words;

    // What the markup carries: the rule's name, and the names other classes look for.
    public string Class { get; } = string.Join(' ', words.Where(static w => w is "group" or "peer" || w.StartsWith("group/", StringComparison.Ordinal) || w.StartsWith("peer/", StringComparison.Ordinal)).Prepend("ui-" + name));
}

sealed class Part(string name, string component)
{
    public string Name { get; } = name;
    public string Component { get; } = component;
    public Dictionary<string, string?> Defaults { get; } = new(StringComparer.Ordinal);
    public List<ClassRule> Rules { get; } = [];
    public List<Axis> Axes { get; } = [];
    public List<string> Written { get; } = [];
    public Dictionary<string, string[]> Takes { get; } = new(StringComparer.Ordinal);
    public Dictionary<JsxElement, string> ClassOf { get; } = new(ReferenceEqualityComparer.Instance);
    public JsxElement? Root { get; set; }
    public JsxElement? Main { get; set; }
    public ClassRule? MainRule { get; private set; }

    public ClassRule Add(string name, IReadOnlyList<string> words, bool main)
    {
        var rule = new ClassRule(Rules.Exists(r => r.Name == name) ? name + "-" + (Rules.Count + 1) : name, words);
        Rules.Add(rule);
        if (main)
        {
            MainRule = rule;
        }

        return rule;
    }

    // The variants, and the props that are only a data attribute with a default: `size = "default"` of an alert dialog.
    public IEnumerable<Axis> Choices() => Axes.Concat(Defaults
        .Where(d => d.Value is not null && Axes.TrueForAll(a => a.Name != d.Key) && Values(d.Key) is not null)
        .Select(d => new Axis(d.Key, d.Value, Values(d.Key)!)));

    private (string, string)[]? Values(string prop) => (Name, prop) switch
    {
        // Said by another part's type, not by the part's own.
        ("FieldLegend", "variant") => [("legend", ""), ("label", "")],
        ("Separator" or "ButtonGroupSeparator" or "Tabs", "orientation") => [("horizontal", ""), ("vertical", "")],
        ("InputGroupButton", "variant") => [("ghost", ""), ("default", ""), ("outline", ""), ("secondary", ""), ("destructive", ""), ("link", "")],
        ("NativeSelect", "size") => [("default", ""), ("sm", "")],
        _ when Takes.TryGetValue(prop, out var values) => [.. values.Select(static v => (v, ""))],
        _ => null,
    };
}
