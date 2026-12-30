#:package Acornima.Extras
#:property PublishAot=false
// Writes the pilot kit (src/Rask.Shadcn) from shadcn's published files in scripts/shadcn/snapshot: C# parts, their CSS in both looks,
// the icons, the examples in C# and their docs pages.
//   dotnet run scripts/shadcn/generate.cs            writes
//   dotnet run scripts/shadcn/generate.cs -- --check writes nothing; exit 1 when a file differs from what the snapshot gives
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
    "separator", "button", "label", "input", "textarea", "input-group", "field", "sheet", "dialog", "alert-dialog", "dropdown-menu",
    "table", "pagination", "empty", "select", "combobox", "popover", "calendar", "checkbox", "switch",
];
string[] documented = ["button", "input", "label", "field"];
string[] looks = ["nova", "vega"];

// The element a Base UI piece is when nothing but its look is asked of it, and the role Base UI gives it.
var tags = new Dictionary<string, (string Tag, string? Role)>(StringComparer.Ordinal)
{
    ["ButtonPrimitive"] = ("button", null), ["SeparatorPrimitive"] = ("div", "separator"),
    ["SheetPrimitive.Title"] = ("h2", null), ["SheetPrimitive.Description"] = ("p", null),
    ["DialogPrimitive.Title"] = ("h2", null), ["DialogPrimitive.Description"] = ("p", null),
    ["AlertDialogPrimitive.Title"] = ("h2", null), ["AlertDialogPrimitive.Description"] = ("p", null),
    ["PopoverPrimitive.Title"] = ("h2", null), ["PopoverPrimitive.Description"] = ("p", null),
    ["MenuPrimitive.Group"] = ("div", "group"), ["MenuPrimitive.GroupLabel"] = ("div", null), ["MenuPrimitive.Separator"] = ("div", "separator"),
};

// Written by hand in src/Rask.Shadcn: the generator gives them their classes (Look.g.cs) and no type.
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
    "Calendar", "CalendarDayButton",
];

// Not needed by the pilot's form and list: their classes are written, no type is.
string[] later =
[
    "DropdownMenuSub", "DropdownMenuSubTrigger", "DropdownMenuSubContent", "DropdownMenuCheckboxItem", "DropdownMenuRadioGroup",
    "DropdownMenuRadioItem", "InputGroupButton", "InputGroupInput", "InputGroupTextarea",
    "SelectGroup", "SelectLabel", "SelectSeparator", "SelectScrollUpButton", "SelectScrollDownButton",
    "ComboboxValue", "ComboboxTrigger", "ComboboxClear", "ComboboxGroup", "ComboboxLabel", "ComboboxCollection", "ComboboxSeparator",
    "ComboboxChips", "ComboboxChip", "ComboboxChipsInput",
];

// Props that mean something else in Rask, and ones a part does not take.
var inputTypes = new Dictionary<string, string>(StringComparer.Ordinal) { ["email"] = "Email", ["password"] = "Password", ["file"] = "File", ["tel"] = "Tel", ["text"] = "Text", ["date"] = "Date", ["number"] = "Number", ["search"] = "Search" };

// Rows Base UI focuses as the pointer goes over them. Core lights the row and leaves the focus where it was.
string[] lit = ["SelectItem", "DropdownMenuItem"];

// What takes a part's look without being written: a form whose own children are fields lays them out as shadcn's FieldGroup does.
var stands = new Dictionary<string, string>(StringComparer.Ordinal) { ["field-group"] = "form:has(> [data-slot=field])" };

// Parts that are components of several elements: their data-* and aria-* are pairs, not an element's steps.
string[] plain = ["Field", "Input", "Textarea", "Checkbox", "Switch"];

// Icon names lucide-react keeps under another name than lucide-static's file.
var iconAliases = new Dictionary<string, string>(StringComparer.Ordinal) { ["MoreHorizontal"] = "ellipsis" };

// Classes shadcn's CLI, not Tailwind, gives a meaning: a word for a feature the pilot leaves out, or a font hook.
string[] cliWords = ["cn-menu-target", "cn-menu-translucent", "cn-rtl-flip"];

// What tailwind-merge takes out of a part's classes because a later one says the same: read off the files shadcn's site serves.
var merged = new HashSet<(string Look, string Part, string Word)>();

// Sentences of the docs that speak of React, said for C#. The key is the original: when shadcn changes it, the run stops and shows it.
var wordings = JsonNode.Parse(File.ReadAllText("scripts/shadcn/wordings.json"))!.AsObject().ToDictionary(static w => w.Key, static w => (string)w.Value!, StringComparer.Ordinal);

// ---- The run ----------------------------------------------------------------------------------------------------------------------

const string Snapshot = "scripts/shadcn/snapshot";
const string Kit = "src/Rask.Shadcn";
const string Sample = "tests/Rask.Shadcn.Sample";
var check = args.Contains("--check");
var stops = new List<string>();
var output = new SortedDictionary<string, string>(StringComparer.Ordinal);
var esbuild = Esbuild();
VerifySnapshot();

var styles = looks.ToDictionary(static look => look, look => Rules(File.ReadAllText($"{Snapshot}/shadcn/styles/{look}.css")));
var parts = new List<Part>();
foreach (var component in components)
{
    parts.AddRange(Read(component));
}

var byName = parts.ToDictionary(static p => p.Name, StringComparer.Ordinal);
var known = hand.Concat(later).ToHashSet(StringComparer.Ordinal);
foreach (var stale in known.Where(name => !byName.ContainsKey(name)))
{
    stops.Add($"{stale} has a line in the table and is no longer a part of shadcn's.");
}

CrossCheck();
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
        looks.Select(look => KeyValuePair.Create(look, (JsonNode?)string.Join(' ', p.Rule.Words.SelectMany(w => Expand(look, w)).Where(w => !merged.Contains((look, p.Name, w))).Select(static w => w == "cn-font-heading" ? "font-heading" : w))))
            .Append(KeyValuePair.Create("ours", (JsonNode?)p.Rule.Class)))))).ToJsonString());
    return 0;
}

if (stops.Count > 0)
{
    Console.Error.WriteLine(string.Join('\n', stops.Distinct().Select(static stop => "STOP " + stop)));
    return 1;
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
    using var process = Process.Start(new ProcessStartInfo(esbuild, "--jsx=preserve --loader=tsx --charset=utf8") { RedirectStandardInput = true, RedirectStandardOutput = true })!;
    process.StandardInput.Write(source);
    process.StandardInput.Close();
    var script = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return new JsxParser(new JsxParserOptions()).ParseModule(script);
}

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

static string[] Words(string classes) => classes.Split((char[])[' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);

List<Part> Read(string component)
{
    var program = Parse(File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx"));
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
    if (Attribute(element, "className") is not { } value)
    {
        return;
    }

    var literal = new List<string>();
    Cva? cva = null;
    IEnumerable<Node> written = value is CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var given } ? given : [value];
    foreach (var argument in written)
    {
        switch (argument)
        {
            case Identifier { Name: "className" }: break;
            case var text when Text(text) is { } classes: literal.AddRange(Words(classes)); break;
            case CallExpression { Callee: Identifier { Name: var called } } when variants.TryGetValue(called, out var found): cva = found; break;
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
    var rule = part.Add(name, literal, main);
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
            var served = Functions(Parse((string)json["files"]![0]!["content"]!), static w => w);
            var ours = Functions(Parse(File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx")), words => words.SelectMany(w => Expand(look, w)));
            foreach (var (name, classes) in ours)
            {
                var other = served.GetValueOrDefault(name) ?? [];
                string[] extra = [.. classes.Except(other).Order(StringComparer.Ordinal)], missing = [.. other.Except(classes).Order(StringComparer.Ordinal)];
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
            if (lit.Contains(part))
            {
                words = [.. words.Select(static w => w.Replace("focus:", "data-highlighted:", StringComparison.Ordinal))];
            }

            Rule(plain, rule.Name, words.Where(static w => !IsState(w)));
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
    $"{open} <auto-generated/> by scripts/shadcn/generate.cs from shadcn/ui (MIT, Copyright (c) 2023 shadcn); see src/Rask.Shadcn/NOTICES.txt.{close}\n";

// ---- C# ---------------------------------------------------------------------------------------------------------------------------

void WriteParts()
{
    foreach (var component in parts.GroupBy(static p => p.Component))
    {
        var enums = new StringBuilder();
        var types = new StringBuilder();
        foreach (var part in component.Where(p => !known.Contains(p.Name)))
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

        output[$"{Kit}/Generated/{Pascal(component.Key)}.g.cs"] = Notice("//", "") + "#nullable enable\nnamespace Rask.Shadcn;\n"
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
    var slot = Text(Attribute(root, "data-slot"));
    var body = new StringBuilder();
    foreach (var axis in part.Choices())
    {
        body.Append(CultureInfo.InvariantCulture, $"    /// <summary>shadcn's <c>{axis.Name}</c>; <c>{axis.Default}</c> when unset.</summary>\n    public Ui.{part.Name}{Pascal(axis.Name)}? {Pascal(axis.Name)} {{ get; set; }}\n\n");
    }

    body.Append(CultureInfo.InvariantCulture, $"    /// <inheritdoc />\n    protected override string? TagName => {(part.Name is "Button" ? "Tag" : $"\"{tag}\"")};\n\n");
    body.Append(CultureInfo.InvariantCulture, $"    private protected override string Slot => \"{slot}\";\n");
    if (role is not null)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? PartRole => \"{role}\";\n");
    }

    if (Text(Attribute(root, "aria-label")) is { } label)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? PartLabel => \"{label}\";\n");
    }

    var marks = root.OpeningElement.Attributes.OfType<JsxAttribute>()
        .Select(static a => (Name: ((JsxIdentifier)a.Name).Name, Value: (a.Value as JsxExpressionContainer)?.Expression))
        .Where(static a => a.Name.StartsWith("data-", StringComparison.Ordinal) && a.Value is Identifier)
        .Select(a => (Mark: a.Name[5..], Prop: ((Identifier)a.Value!).Name)).ToList();
    if (element == "SeparatorPrimitive")
    {
        marks.Add(("orientation", "orientation")); // Base UI writes it, and shadcn's classes read it
    }

    foreach (var (mark, prop) in marks)
    {
        if (part.Choices().FirstOrDefault(c => c.Name == prop) is not { } axis)
        {
            if (prop != "inset")
            {
                stops.Add($"{part.Name}: data-{mark} is {prop}, which is no variant.");
            }

            continue;
        }

        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override (string Name, string Value)? Mark => (\"{mark}\", {Switch(axis, static v => v)});\n");
    }

    var classes = string.Join(' ', new[] { under is null ? null : ClassOf(under), part.MainRule?.Class }.Where(static c => c is not null));
    if (classes.Length > 0 || part.Axes.Count > 0)
    {
        var pieces = part.Axes.Select(axis => Switch(axis, value => axis.Values.First(v => v.Value == value).Classes));
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? Look => {string.Join(" + \" \" + ", pieces.Select(static p => $"({p})").Prepend($"\"{classes}\""))};\n");
    }

    types.Append(CultureInfo.InvariantCulture, $"\n/// <summary>shadcn's <c>{part.Name}</c>: a <c>&lt;{tag}&gt;</c>.</summary>\npublic sealed partial class Ui{part.Name} : UiPart\n{{\n{body}}}\n");

    string Switch(Axis axis, Func<string, string> of) =>
        $"{Pascal(axis.Name)} switch {{ {string.Join(", ", axis.Values.Where(v => v.Value != axis.Default).Select(v => $"Ui.{part.Name}{Pascal(axis.Name)}.{Pascal(v.Value)} => \"{of(v.Value)}\""))}, _ => \"{of(axis.Default!)}\" }}";
}

(string Tag, string? Role) TagOf(Part part)
{
    var element = Name(part.Main!);
    return char.IsLower(element[0]) ? (element, null) : tags.TryGetValue(element, out var mapped) ? mapped : ("div", null);
}

static string? ClassOf(Part part) => part.MainRule?.Class;

// Every class name the parts written by hand draw with.
void WriteLook()
{
    var look = new StringBuilder(Notice("//", "") + "#nullable enable\nnamespace Rask.Shadcn;\n\n/// <summary>The class each part of shadcn's is drawn with, by its name.</summary>\ninternal static class Look\n{\n");
    foreach (var rule in parts.Where(p => known.Contains(p.Name) || p.Name is "Button" or "InputGroup" or "InputGroupAddon").SelectMany(static p => p.Rules).DistinctBy(static r => r.Name))
    {
        look.Append(CultureInfo.InvariantCulture, $"    internal const string {Pascal(rule.Name)} = \"{rule.Class}\";\n");
    }

    output[$"{Kit}/Generated/Look.g.cs"] = look.Append("}\n").ToString();
}

void WriteIcons()
{
    var icons = new StringBuilder("// <auto-generated/> by scripts/shadcn/generate.cs from lucide-static (ISC); see src/Rask.Shadcn/NOTICES.txt.\n#nullable enable\nnamespace Rask.Shadcn;\n\n/// <summary>Lucide's icons, drawn where they stand: <c>Ui.Button[Lucide.Plus, \"New\"]</c>.</summary>\npublic static partial class Lucide\n{\n");
    foreach (var file in Directory.EnumerateFiles($"{Snapshot}/lucide-static/icons").Order(StringComparer.Ordinal))
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var svg = File.ReadAllText(file);
        var inner = Regex.Replace(svg[(svg.IndexOf('>', svg.IndexOf("<svg", StringComparison.Ordinal)) + 1)..svg.LastIndexOf("</svg>", StringComparison.Ordinal)], @"\s*\n\s*", "").Replace(" />", "/>", StringComparison.Ordinal);
        icons.Append(CultureInfo.InvariantCulture, $"    /// <summary><c>{name}</c></summary>\n    public static LucideIcon {Pascal(name)} => LucideIcon.Of(\"{name}\", \"\"\"{inner}\"\"\");\n\n");
    }

    output[$"{Kit}/Generated/Lucide.g.cs"] = icons.ToString().TrimEnd('\n') + "\n}\n";
}

// ---- Examples and docs ------------------------------------------------------------------------------------------------------------

(Dictionary<string, string> Written, List<string> Skipped) WriteExamples()
{
    var written = new Dictionary<string, string>(StringComparer.Ordinal);
    var skipped = new List<string>();
    foreach (var file in Directory.EnumerateFiles($"{Snapshot}/shadcn/examples", "*.tsx").Order(StringComparer.Ordinal))
    {
        var name = Path.GetFileNameWithoutExtension(file);
        if (name.EndsWith("-rtl", StringComparison.Ordinal))
        {
            skipped.Add(name + " (right to left)");
            continue;
        }

        try
        {
            var program = Parse(File.ReadAllText(file));
            var function = program.Body.OfType<ExportDefaultDeclaration>().Select(static e => e.Declaration).Concat(program.Body.OfType<ExportNamedDeclaration>().Select(static e => (Node?)e.Declaration)).OfType<FunctionDeclaration>().First();
            var statement = function.Body.Body.OfType<ReturnStatement>().Single();
            if (function.Body.Body.Count > 1 || program.Body.Any(static n => n is VariableDeclaration))
            {
                throw new NotSupportedException("has logic");
            }

            written[name] = Markup((JsxElement)statement.Argument!, 8);
        }
        catch (NotSupportedException why)
        {
            skipped.Add($"{name} ({why.Message})");
        }
    }

    var source = new StringBuilder(Notice("//", "") + "#nullable enable\nusing Rask.Shadcn;\n\nnamespace Parcels.Docs;\n");
    foreach (var (name, markup) in written)
    {
        source.Append(CultureInfo.InvariantCulture, $"\npublic sealed partial class {Pascal(name)}Example : Component\n{{\n    protected override Component? Render() =>\n        {markup};\n}}\n");
    }

    output[$"{Sample}/Docs/Generated/Examples.g.cs"] = source.ToString();
    return (written, skipped);
}

string Markup(JsxElement element, int indent)
{
    var name = Name(element);
    var chain = new StringBuilder();
    var attributes = element.OpeningElement.Attributes.ToList();
    if (name == "a" && Attribute(element, "className") is CallExpression { Callee: Identifier { Name: "buttonVariants" }, Arguments: [ObjectExpression look] })
    {
        // A link that looks like a button: Rask's button is one when it is given an address.
        chain.Append("Ui.Button").Append(string.Concat(look.Properties.Select(static p => "." + Pascal(Text(((Property)p).Value)!))));
        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "className" } });
        name = "Button";
    }
    else if (name.EndsWith("Icon", StringComparison.Ordinal) || Regex.IsMatch(name, "^Icon[A-Z]"))
    {
        var icon = name.EndsWith("Icon", StringComparison.Ordinal) ? name[..^4] : name[4..];
        chain.Append("Lucide.").Append(iconAliases.TryGetValue(icon, out var alias) ? Pascal(alias) : icon);
    }
    else if (char.IsLower(name[0]))
    {
        chain.Append(name == "form" ? throw new NotSupportedException("a form of Rask has a model") : Pascal(name));
    }
    else if (byName.ContainsKey(name) && !later.Contains(name))
    {
        chain.Append("Ui.").Append(name);
    }
    else
    {
        throw new NotSupportedException("needs " + name);
    }

    foreach (var attribute in attributes.OrderBy(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } && (n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal))))
    {
        chain.Append(attribute is JsxAttribute written ? Step(name, written) : throw new NotSupportedException("spreads props"));
    }

    var children = element.Children.Select(child => Child(child, indent + 4)).Where(static c => c is not null).ToList();
    if (children.Count == 0)
    {
        return chain.ToString();
    }

    var flat = string.Join(", ", children);
    var oneLine = children.TrueForAll(static c => !c!.Contains('\n', StringComparison.Ordinal)) && flat.Length + chain.Length + indent < 130 && children.Count <= 3 && !children.Exists(static c => c!.Contains('[', StringComparison.Ordinal));
    var pad = new string(' ', indent + 4);
    return oneLine ? $"{chain}[{flat}]" : $"{chain}[\n{pad}{string.Join(",\n" + pad, children)}\n{new string(' ', indent)}]";
}

string Step(string element, JsxAttribute attribute)
{
    var name = ((JsxIdentifier)attribute.Name).Name;
    var value = attribute.Value is JsxExpressionContainer { Expression: var inner } ? inner : attribute.Value;
    var text = Text(value) ?? value switch { null => "true", NumericLiteral n => n.Raw, BooleanLiteral b => b.Raw, _ => null };
    if (text is null)
    {
        throw new NotSupportedException($"{name} is an expression");
    }

    var quoted = "\"" + text.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    return name switch
    {
        "className" => $".Class({quoted})",
        "variant" or "size" or "orientation" when text == "default" => "",
        // `Ui.Button.Link` is the <link> tag every component inherits an entry for, so the step can't be said by its value alone.
        "variant" when text is "link" or "label" => $".Variant(Ui.{element}Variant.{Pascal(text)})",
        "variant" or "size" or "orientation" => "." + Pascal(text),
        "htmlFor" => $".For({quoted})",
        "id" or "placeholder" or "href" => $".{Pascal(name)}({quoted})",
        "defaultValue" => $".Value({quoted})",
        "type" when element is "Button" => text == "button" ? "" : "." + Pascal(text),
        "type" when element is "Input" && inputTypes.TryGetValue(text, out var type) => $".Type(InputType.{type})",
        "defaultChecked" when element is not ("Checkbox" or "Switch") => "", // shadcn's slip: a label has none
        "disabled" or "required" or "defaultChecked" => text == "true" ? "." + (name == "defaultChecked" ? "Checked" : Pascal(name)) + "()" : "",
        "rows" => $".Rows({text})",
        "autoComplete" => $".Autocomplete({quoted})",
        _ when name.StartsWith("aria-", StringComparison.Ordinal) => plain.Contains(element) ? $".Aria((\"{name[5..]}\", {quoted}))" : $".Aria(\"{name[5..]}\", {quoted})",
        "data-icon" => "", // the button marks its icons by where they stand
        _ when name.StartsWith("data-", StringComparison.Ordinal) => plain.Contains(element) ? $".Data((\"{name[5..]}\", {quoted}))" : $".Data(\"{name[5..]}\", {quoted})",
        _ => throw new NotSupportedException($"{element} takes {name}"),
    };
}

string? Child(Node child, int indent)
{
    switch (child)
    {
        case JsxText { Value: var raw }:
            // JSX's own rule: a line break and the spaces around it are nothing.
            var text = string.Join(' ', raw.Split('\n').Select((line, i) => i == 0 ? line.TrimEnd() : line.Trim()).Where(static l => l.Length > 0));
            return text.Length == 0 ? null : "\"" + System.Net.WebUtility.HtmlDecode(text).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        case JsxExpressionContainer { Expression: JsxEmptyExpression }:
            return null;
        case JsxExpressionContainer { Expression: var inner } when Text(inner) is { } literal:
            return "\"" + literal + "\"";
        case JsxElement element:
            return Markup(element, indent);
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
        var page = new StringBuilder(Notice("//", "") + $"#nullable enable\nusing Rask.Shadcn;\n\nnamespace Parcels.Docs;\n\n[Route(\"/docs/{component}\")]\npublic sealed partial class {Pascal(component)}Page : Component\n{{\n    protected override Component? Render() => DocPage.Title({Quote(title)}).Description({Quote(Say(description))})[\n");
        string[] left = ["Installation", "RTL", "Cursor"];
        foreach (var section in Regex.Split(text[front.Length..], @"^(?=##+ )", RegexOptions.Multiline))
        {
            var heading = Regex.Match(section, @"\A##+ (.*)\n");
            if (left.Contains(heading.Groups[1].Value))
            {
                continue;
            }

            if (heading.Success)
            {
                page.Append(CultureInfo.InvariantCulture, $"        H2[{Quote(heading.Groups[1].Value)}],\n");
            }

            foreach (var block in Regex.Split(section[heading.Length..], @"\n\s*\n").Select(static b => b.Trim()).Where(static b => b.Length > 0))
            {
                var preview = Regex.Match(block, @"\A<ComponentPreview\b[^>]*?\bname=""([\w-]+)""[^>]*/>\z", RegexOptions.Singleline);
                if (preview.Success)
                {
                    var name = preview.Groups[1].Value;
                    page.Append(examples.Written.TryGetValue(name, out var code)
                        ? $"        DocExample.Name(\"{name}\").Code(\"\"\"\"\n{Regex.Replace(code, "^        ", "", RegexOptions.Multiline)}\n\"\"\"\")[{Pascal(name)}Example],\n"
                        : $"        DocMissing.Name(\"{name}\"),\n");
                    continue;
                }

                if (block.StartsWith("import ", StringComparison.Ordinal) || block.StartsWith("```tsx", StringComparison.Ordinal) && block.Contains("import ", StringComparison.Ordinal))
                {
                    continue; // nothing to import: Ui is there
                }

                if (block.StartsWith("```", StringComparison.Ordinal))
                {
                    var code = Regex.Replace(block, @"\A```\w*[^\n]*\n|\n```\z", "");
                    var language = Regex.Match(block, @"\A```(\w*)").Groups[1].Value;
                    page.Append(CultureInfo.InvariantCulture, $"        DocCode.Code(\"\"\"\"\n{(language == "tsx" ? Said(block) ?? Translated(code) : code)}\n\"\"\"\"),\n");
                }
                else if (block.StartsWith("| Prop", StringComparison.Ordinal))
                {
                    page.Append(CultureInfo.InvariantCulture, $"        DocTable.Rows([{string.Join(", ", Steps(block))}]),\n");
                }
                else
                {
                    page.Append(CultureInfo.InvariantCulture, $"        DocText.Text({Quote(Say(block))}),\n");
                }
            }
        }

        output[$"{Sample}/Docs/Generated/{Pascal(component)}Page.g.cs"] = page.ToString().TrimEnd('\n').TrimEnd(',') + "\n    ];\n}\n";
    }

    stops.AddRange(wordings.Keys.Where(key => !used.Contains(key)).Select(static key => "wordings.json says a sentence shadcn no longer does: " + key));

    static string Quote(string text) => text.Contains('\n', StringComparison.Ordinal) ? "\"\"\"\"\n" + text + "\n\"\"\"\"" : "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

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
        plain = Regex.Replace(plain, @"`(?:variant|size|orientation)=""([\w-]+)""`", static m => $"`.{Pascal(m.Groups[1].Value)}`");
        plain = Regex.Replace(plain, @"\n[ \t]+(?=\w)", "\n");
        if (Regex.IsMatch(plain, @"<[A-Z]|`[^`]*[=<{][^`]*`|\bprops?\b|React|className|npx|/docs/(?!(?:button|input|label|field)\))"))
        {
            stops.Add("a sentence about React with no line in wordings.json: " + new JsonObject { [sentence] = "" }.ToJsonString());
        }

        return plain;
    }

    // A block of JSX in the text goes the way an example does.
    string Translated(string code)
    {
        try
        {
            return Markup((JsxElement)((ExpressionStatement)Parse("(" + code + "\n)").Body[0]).Expression, 0);
        }
        catch (NotSupportedException why)
        {
            stops.Add($"a block of JSX ({why.Message}) with no line in wordings.json: " + new JsonObject { ["```tsx\n" + code + "\n```"] = "" }.ToJsonString());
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
        ("FieldLegend", "variant") => [("legend", ""), ("label", "")],
        ("Separator", "orientation") => [("horizontal", ""), ("vertical", "")],
        ("AlertDialogContent", "size") or ("Switch", "size") or ("SelectTrigger", "size") => [("default", ""), ("sm", "")],
        ("SheetContent", "side") => [("right", ""), ("left", ""), ("top", ""), ("bottom", "")],
        ("DropdownMenuItem", "variant") => [("default", ""), ("destructive", "")],
        _ => null,
    };
}
