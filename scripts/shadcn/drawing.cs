// The drawing half of a part that behaves: shadcn's JSX as C#, element by element. What a Base UI piece DOES is written by hand under
// the piece's own name, and the drawing calls it: `<DialogPrimitive.Close>` is DialogPrimitive.Close(…) or, where the part keeps state of
// its own, a method Close of the part or of the class it stands on. What is not found by hand is only an element.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Acornima.Ast;
using Acornima.Jsx.Ast;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Jsx;

// What a Base UI piece is before anything is written by hand: its element, the role Base UI gives it, the class a part made of it stands on, and, for one that is
// the element written in it, what is around words alone.
internal sealed record Piece(string? Tag, string? Role = null, string? Stands = null, string? Around = null);

// The C# written by hand in src/Rask.Ui, as far as the drawings ask of it.
internal sealed class HandCode
{
    private readonly ILookup<string, TypeDeclarationSyntax> _types;

    public HandCode(IEnumerable<string> sources) =>
        _types = sources.SelectMany(static text => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            .ToLookup(static t => t.Identifier.Text, StringComparer.Ordinal);

    public string? Base(string type) => _types[type].Select(static t => t.BaseList?.Types.Select(static b => Regex.Replace(b.Type.ToString(), "<.*", "")).FirstOrDefault(static b => b.StartsWith("Ui", StringComparison.Ordinal) || b == "Component")).FirstOrDefault(static b => b is not null);

    // What a component's page stands on says what it is under a heading: its summary is shadcn's sentence.
    public bool Speaks(string type) => _types[type].Any(static t => t.GetLeadingTrivia().ToFullString() is var said && (said.Contains("<summary>", StringComparison.Ordinal) || said.Contains("<b>API Reference</b>", StringComparison.Ordinal)));

    // The member of that name in the type or in what it stands on.
    public bool Has(string? type, string member, string? until = null)
    {
        for (var at = type; at is not null && at != until; at = Base(at))
        {
            if (_types[at].SelectMany(static t => t.Members).Any(m => m is MethodDeclarationSyntax method && method.Identifier.Text == member || m is PropertyDeclarationSyntax property && property.Identifier.Text == member))
            {
                return true;
            }
        }

        return false;
    }

    // Whether that member is a yes or a no.
    public bool IsTruth(string? type, string member)
    {
        for (var at = type; at is not null; at = Base(at))
        {
            if (_types[at].SelectMany(static t => t.Members).OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.Text == member) is { } said)
            {
                return said.Type.ToString() == "bool";
            }
        }

        return false;
    }

    // Written by hand and no element, nor a box around one: a dialog is only its trigger and its window.
    public bool IsBare(string type)
    {
        var at = Base(type);
        while (at is not null and not "Component" and not "UiPart" and not "UiBlock" and not "UiLinkPart")
        {
            at = Base(at);
        }

        return at is "Component";
    }

    public string? About(string type) => _types[type].Select(static t => Regex.Match(t.GetLeadingTrivia().ToFullString(), @"<summary>\s*(.*?)\s*</summary>", RegexOptions.Singleline)).FirstOrDefault(static m => m.Success)?.Groups[1].Value;
}

internal sealed record DrawingTables(
    IReadOnlyDictionary<string, Part> Parts, IReadOnlyDictionary<string, Piece> Pieces, HandCode Hand, IReadOnlySet<string> Nothing, IReadOnlySet<string> Open, IReadOnlySet<string> Controls, IReadOnlyDictionary<string, string> Stands, IReadOnlyDictionary<string, string> DrawnIn, IReadOnlyDictionary<string, string[]> LeftOut, IReadOnlyDictionary<string, string> About,
    Func<string, string> Spoken, Func<string, string> IconName, Func<Part, string> Source);

internal sealed class Drawing(Part own, DrawingTables tables)
{
    // The part, or where shadcn draws it with another part of the kit, that part with this one's name, slot, class and presets.
    private readonly Part part = Over(own, tables);

    // A prop that is not said by a type of the kit's own: what it is called in Base UI, and its type here.
    private static readonly Dictionary<string, string> Places = new(StringComparer.Ordinal) { ["side"] = "Ui.Side", ["align"] = "Ui.Align" };

    private static readonly string[] Written = ["ref", "className", "children", "render", "key", "style", "nativeButton", "thumbAlignment"];

    private readonly string _type = tables.DrawnIn.GetValueOrDefault(own.Name) ?? "Ui" + own.Name + (tables.Open.Contains(own.Name) ? "Base" : "");
    private string? _stands;
    private bool _control; // drawn by a method of its own, over the element it is handed
    private int _within; // how deep in the elements of a part that is one element
    private string? _index; // what a part drawn once for each of several is told apart by
    private readonly HashSet<JsxElement> _handed = new(ReferenceEqualityComparer.Instance); // drawn inside the part it was handed to
    private bool _earlier; // drawn in place of the part, with nothing of what it does
    private bool _element; // the part is one element, with every step an element takes; else a box that draws itself
    private readonly List<(string Name, string Value)> _place = [];
    private readonly SortedDictionary<string, string> _choices = new(StringComparer.Ordinal); // SizeName, SizeLook: a choice as a word and as a class

    // `<DropdownMenuContent data-slot="menubar-content" className="cn-menubar-content" align={align} {...props} />`
    private static Part Over(Part own, DrawingTables tables)
    {
        if (own.Root is not { } root || !ReferenceEquals(root, own.Main) || tables.Open.Contains(Name(root)) || tables.Nothing.Contains(Name(root)) || !tables.Parts.TryGetValue(Name(root), out var under) || under.Root is null || (tables.Hand.IsBare("Ui" + under.Name) && !tables.Controls.Contains(under.Name)))
        {
            return own;
        }

        under = Over(under, tables);
        var whole = new Part(own.Name, own.Component) { Imports = under.Imports, Root = under.Root, Main = under.Main };
        // `<CollapsibleTrigger …>{children}<TraceIcon /></CollapsibleTrigger>`: what the part writes in it is the part's.
        if (ReferenceEquals(under.Root, under.Main) && root.Children.Any(static c => c is JsxElement))
        {
            whole.Root = whole.Main = new JsxElement(under.Main!.OpeningElement, root.Children, under.Main.ClosingElement);
        }

        foreach (var from in new[] { under, own })
        {
            foreach (var (name, preset) in from.Defaults.Where(p => p.Value is not null || !whole.Defaults.ContainsKey(p.Key)))
            {
                whole.Defaults[name] = preset;
            }

            foreach (var (name, truth) in from.Truths)
            {
                whole.Truths[name] = truth;
            }

            foreach (var (name, number) in from.Numbers)
            {
                whole.Numbers[name] = number;
            }

            foreach (var (name, values) in from.Takes)
            {
                whole.Takes[name] = values;
            }

            foreach (var choice in from.Choices())
            {
                whole.Owners[choice.Name] = from.Owners.GetValueOrDefault(choice.Name) ?? from.Name;
            }
        }

        foreach (var (element, look) in under.ClassOf.Concat(ReferenceEquals(whole.Main, under.Main) ? [] : own.ClassOf.Where(o => o.Key != root)))
        {
            whole.ClassOf[element == under.Main ? whole.Main! : element] = look;
        }

        whole.Source = tables.Source(under) + tables.Source(own);
        whole.Over = [.. under.Over, .. root.OpeningElement.Attributes.Where(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } && (n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal)))];
        if (own.ClassOf.GetValueOrDefault(root) is { } more)
        {
            whole.ClassOf[whole.Main!] = under.ClassOf.GetValueOrDefault(under.Main!) is { } less ? less + " " + more : more;
        }

        return whole;
    }

    private string Owner(string axis) => part.Owners.GetValueOrDefault(axis) ?? MadeOf(part, axis) ?? part.Name;

    // A small button's `size` is a button's, of the same names.
    private string? MadeOf(Part of, string axis) => of.Root is { } root && (tables.Open.Contains(Name(root)) ? Name(root) : Attribute(root, "render") is JsxElement made && tables.Open.Contains(Name(made)) ? Name(made) : null) is { } most
        ? tables.Parts[most].Axes.Exists(a => a.Name == axis) ? most : MadeOf(tables.Parts[most], axis) : null;

    private string Source => part.Source ?? tables.Source(part);

    private bool IsLeftOut(string prop) => tables.LeftOut.GetValueOrDefault(part.Name)?.Contains(prop) == true;

    // `const { modal } = useDrawer()`: what the parts around it say, by hand under the same name.
    private bool IsTold(string name) => !part.Defaults.ContainsKey(name) && (tables.Hand.IsTruth(_type, Pascal(name)) || tables.Hand.IsTruth(_stands, Pascal(name)));

    private bool Hooked(string member) => tables.Hand.Has(_type, member) || tables.Hand.Has(_stands, member);

    /// <summary>The generated half, or why there can be none.</summary>
    public string Write()
    {
        var root = part.Root ?? throw new NotSupportedException("draws nothing");
        while (tables.Pieces.GetValueOrDefault(Real(Name(root))) is { Tag: "" } && root.Children.OfType<JsxElement>().ToList() is [var only])
        {
            root = only; // `<AccordionPrimitive.Header>`: a box the browser's own element does without
        }

        var at = Name(root);
        var piece = tables.Pieces.GetValueOrDefault(Real(Name(part.Main ?? root)));
        // `<AlertDialogPrimitive.Close render={<Button />} {...props} />` is a button, with everything that can be said of one.
        var based = ReferenceEquals(root, part.Main) && Attribute(root, "render") is JsxElement made && tables.Open.Contains(Name(made)) ? made : root;
        var under = tables.Open.Contains(Name(based)) && ReferenceEquals(root, part.Main) && !tables.Stands.ContainsKey(own.Name) ? tables.Parts[Name(based)] : null;
        _stands = tables.Hand.Base(_type) ?? tables.Stands.GetValueOrDefault(own.Name) ?? (under is not null ? "Ui" + under.Name + "Base" : null) ?? piece?.Stands ?? ( char.IsLower(at[0]) && ReferenceEquals(root, part.Main) ? "UiPart" : "UiBlock");
        _element = IsElement(_stands);
        var body = new StringBuilder();
        foreach (var (name, type, preset) in Props(under))
        {
            body.Append(CultureInfo.InvariantCulture, $"    /// <summary>{About(name, preset)}</summary>\n    public {type}? {Pascal(name)} {{ get; set; }}\n\n");
        }

        if (tables.Controls.Contains(own.Name))
        {
            return Control(root, body.ToString());
        }

        if (tables.DrawnIn.ContainsKey(own.Name))
        {
            // Plain and bound are two components: what both draw is a class of its own, which each hands what it holds.
            var given = string.Concat(part.Given.Select(g => $"\n    private Component? {Pascal(g.Key)} => {Case(g.Value)};\n"));
            return $"\ninternal sealed partial class {_type}\n{{\n    /// <summary>shadcn's drawing of <c>{part.Name}</c>.</summary>\n    internal Component{(part.Without is null ? "" : "?")} Drawn() =>\n        {(part.Without is null ? "" : $"{Pascal(part.Without)} is null ? null : ")}{Drawn(root, 8)};\n{given}}}\n";
        }

        var drawing = _element ? Element(root, based, under, piece) : Block(root);
        body.Append(string.Concat(_choices.Select(static c => $"    private string {c.Key} => {c.Value};\n\n"))).Append(drawing);
        var does = _stands is "UiPart" or "UiBlock" or "UiButtonBase" ? null : tables.Hand.About(_stands) is { } about ? Regex.Replace(about, @"^shadcn's <c>\w+</c>: ", "") : null;
        var named = tables.Hand.Speaks(_type) ? "" : $"/// <summary>shadcn's <c>{part.Name}</c>{(does is null ? "." : ": " + char.ToLowerInvariant(does[0]) + does[1..])}</summary>\n";
        return $"\n{named}public {(tables.Open.Contains(own.Name) ? "abstract" : "sealed")} partial class {_type}{(tables.Hand.Base(_type) is null ? " : " + _stands : "")}\n{{\n{body.ToString().TrimEnd('\n')}\n}}\n"
            + (tables.Open.Contains(own.Name) ? $"\n/// <inheritdoc />\npublic sealed partial class Ui{own.Name} : {_type};\n" : "");
    }

    // if (type === "success") icon = … ; if (type === "info") icon = …
    private string Case(List<(Node Test, JsxElement Drawn)> cases)
    {
        var asked = cases.Select(static c => c.Test is BinaryExpression { Operator: Acornima.Operator.StrictEquality, Left: Identifier { Name: var of }, Right: var right } && Text(right) is { } value ? (Of: of, Value: value) : throw new NotSupportedException("asks more than what something is")).ToList();
        return asked.DistinctBy(static a => a.Of).ToList() is [var one]
            ? $"{Pascal(one.Of)} switch\n    {{\n{string.Concat(cases.Zip(asked).Select(c => $"        \"{c.Second.Value}\" => {Drawn(c.First.Drawn, 8)},\n"))}        _ => null,\n    }}"
            : throw new NotSupportedException("asks of several things at once");
    }

    private bool IsElement(string type)
    {
        for (var at = type; at is not null; at = tables.Hand.Base(at))
        {
            if (at is "UiPart" or "UiLinkPart" || at.EndsWith("Base", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // ---- The part's own steps -----------------------------------------------------------------------------------------------------

    private IEnumerable<(string Name, string Type, string? Preset)> Props(Part? under, bool all = false)
    {
        var source = Source;
        foreach (var (name, preset) in part.Defaults)
        {
            var called = Pascal(name);
            if (name is "className" or "children" or "render" or "style" || IsLeftOut(name) || (!all && Hooked(called)) || Has("UiPart", called))
            {
                continue;
            }

            if (under is not null && IsStep(under, name))
            {
                // the step of what it is made of
            }
            else if (part.Choices().FirstOrDefault(c => c.Name == name) is { } axis)
            {
                yield return (name, $"Ui.{Owner(name)}{called}", axis.Default);
            }
            else if (Places.TryGetValue(name, out var place))
            {
                yield return (name, place, preset);
            }
            else if (under is not null && IsStep(under, name))
            {
                // the step of what it is made of
            }
            else if (part.Truths.TryGetValue(name, out var truth))
            {
                yield return (name, "bool", truth is { } said ? (said ? "true" : "false") : null);
            }
            else if (part.Numbers.TryGetValue(name, out var number))
            {
                yield return (name, "int", number);
            }
            else if (Regex.IsMatch(source, $@"\b{name}\?: boolean"))
            {
                yield return (name, "bool", null);
            }
            else if (Regex.IsMatch(source, $@"\b{name}\?: string") || preset is not null)
            {
                yield return (name, "string", preset);
            }
            else if (!all)
            {
                throw new NotSupportedException($"takes {name}, which is no choice, no number and no words: a member of that name by hand, or a line in leftOut");
            }
        }

        bool Has(string type, string member) => _element && tables.Hand.Has(type, member);
    }

    private bool IsStep(Part of, string name) => of.Axes.Exists(a => a.Name == name) || (of.Root is { } root && tables.Open.Contains(Name(root)) && IsStep(tables.Parts[Name(root)], name)) || of.Defaults.ContainsKey(name);

    private string About(string name, string? preset) =>
        (tables.About.GetValueOrDefault($"{own.Name}.{name}") ?? tables.About.GetValueOrDefault(name + "=" + part.Choices().FirstOrDefault(c => c.Name == name)?.Values[^1].Value) ?? tables.About.GetValueOrDefault(name)) is { } about ? about + (preset is null ? "" : $" <c>{preset}</c> when unset.") : $"shadcn's <c>{name}</c>{(preset is null ? "" : $"; <c>{preset}</c> when unset")}.";

    // ---- A part that is one element -----------------------------------------------------------------------------------------------

    private string Element(JsxElement root, JsxElement based, Part? under, Piece? piece)
    {
        var body = new StringBuilder();
        var written = Whole(root);
        if (under is null && !Hooked("TagName") && !Hooked("PlainTag"))
        {
            body.Append(CultureInfo.InvariantCulture, $"    /// <inheritdoc />\n    protected override string? TagName => \"{(char.IsLower(Name(root)[0]) ? Name(root) : piece?.Tag)}\";\n\n");
        }

        if (Slot(written) is { } slot)
        {
            body.Append(CultureInfo.InvariantCulture, $"    private protected override string Slot => \"{slot}\";\n\n");
        }

        if ((Text(Of(written, "role")) ?? (tables.Hand.Has(_type, "PartRole", "UiPart") || tables.Hand.Has(_stands, "PartRole", "UiPart") ? null : piece?.Role)) is { } role)
        {
            body.Append(CultureInfo.InvariantCulture, $"    private protected override string? PartRole => \"{role}\";\n\n");
        }

        if (under is not null)
        {
            // What the part it is made of is when nothing is said: `variant="outline"`, `variant={isActive ? "outline" : "ghost"}`.
            for (var most = under; most is not null; most = most.Root is { } its && tables.Open.Contains(Name(its)) ? tables.Parts[Name(its)] : null)
            {
                foreach (var axis in most.Axes)
                {
                    var (type, name) = ($"Ui.{most.Name}{Pascal(axis.Name)}", Pascal(axis.Name));
                    if (part.Axes.Exists(a => a.Name == axis.Name))
                    {
                        body.Append(CultureInfo.InvariantCulture, $"    private protected override {type}? {name}Drawn => null; // its own say it\n\n");
                    }
                    else if (Attribute(based, axis.Name) is { } preset)
                    {
                        var says = Preset(most, axis, preset);
                        body.Append(CultureInfo.InvariantCulture, $"    private protected override {type}? {name}Drawn => {name}{(says == "null" ? "" : " ?? " + (says.Contains('?', StringComparison.Ordinal) ? $"({says})" : says))};\n\n");
                    }
                }
            }
        }

        if (part.ClassOf.GetValueOrDefault(root) is { } look)
        {
            body.Append(CultureInfo.InvariantCulture, $"    private protected override string? Look => {Joined((under is null ? "" : "base.Look + \" \" + ") + Looks(root, look))};\n\n");
        }

        // `data-variant={variant}` of a button's own choice, whose words are the button's: by the name of what it is drawn as.
        string? OfUnder(Node a) => under is not null && a is JsxAttribute { Name: JsxIdentifier { Name: var mark }, Value: JsxExpressionContainer { Expression: Identifier { Name: var prop } } } && mark == "data-" + prop && Chosen(under, prop) is { } from
            ? $"(\"{prop}\", {Pascal(prop)}Drawn switch {{ {string.Join(", ", from.Axis.Values.Where(v => v.Value != from.Axis.Default).Select(v => $"Ui.{from.Of}{Pascal(prop)}.{Pascal(v.Value)} => \"{v.Value}\""))}, _ => \"{from.Axis.Default}\" }})" : null;
        (string Of, Axis Axis)? Chosen(Part of, string prop) => of.Axes.Find(a => a.Name == prop) is { } axis ? (of.Name, axis) : of.Root is { } its && tables.Open.Contains(Name(its)) ? Chosen(tables.Parts[Name(its)], prop) : null;
        var handed = written.Select(OfUnder).OfType<string>().ToList();
        if (Marks(written.Where(a => OfUnder(a) is null)).Concat(handed).ToList() is { Count: > 0 } marks)
        {
            body.Append(CultureInfo.InvariantCulture, $"    private protected override (string Name, string? Value)[] Marks => [{(under is null ? "" : ".. base.Marks, ")}{string.Join(", ", marks)}];\n\n");
        }

        if (Names(written).ToList() is { Count: > 0 } names)
        {
            body.Append(CultureInfo.InvariantCulture, $"    private protected override (string Name, string? Value)[] Names => [{(under is null ? "" : ".. base.Names, ")}{string.Join(", ", names)}];\n\n");
        }

        var inside = Kids(root.Children, 4);
        if (inside.Count > 0 && inside is not [".. base.RenderChildren()"])
        {
            body.Append("    internal override Component?[]? ChildrenArray => null; // what is written is not all it draws\n\n    /// <inheritdoc />\n    protected override IEnumerable<Component?> RenderChildren() =>\n    ")
                .Append(List(inside, 4)).Append(";\n");
        }

        return body.ToString();
    }

    private string Preset(Part of, Axis axis, Node said) => said switch
    {
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: var no } => $"{Truth(test)} ? {Preset(of, axis, yes)} : {Preset(of, axis, no)}",
        Identifier { Name: var name } when part.Defaults.GetValueOrDefault(name) is { } preset => preset == axis.Default ? "null" : $"Ui.{of.Name}{Pascal(axis.Name)}.{Pascal(preset)}",
        // `variant ?? "ghost"`: its own where the call site says nothing, as the step before it says already.
        LogicalExpression { Operator: Acornima.Operator.NullishCoalescing, Left: Identifier, Right: var otherwise } => Preset(of, axis, otherwise),
        _ when Text(said) is { } word => word == axis.Default ? "null" : $"Ui.{of.Name}{Pascal(axis.Name)}.{Pascal(word)}",
        _ => throw new NotSupportedException($"is made of a {of.Name} in a way that isn't known"),
    };

    // ---- A control: the browser's own, which a person hands over plain or bound to a member ----------------------------------------

    private string Control(JsxElement root, string steps)
    {
        _control = true;
        var drawn = Of(root, 8);
        var takes = Props(null, all: true).Select(p => $"{p.Type}? {Pascal(p.Name)} = null").Prepend("string? Class");
        var whole = drawn.EndsWith(']') || !Spreads(root);
        if (drawn.Contains("Children", StringComparison.Ordinal))
        {
            takes = takes.Append("IEnumerable<Component?>? Children = null");
        }

        return $"\npublic sealed partial class {_type}\n{{\n{steps}    /// <summary>shadcn's drawing of it over the browser's own control, which is handed over plain or bound to a member.</summary>\n"
            + $"    internal static {(whole ? "Component" : "T")} Drawn<T>(T control, {string.Join(", ", takes)})\n        where T : Element =>\n        {drawn};\n}}\n";
    }

    // ---- A part that draws itself ------------------------------------------------------------------------------------------------

    // By hand beside it: `Outlet` draws it over and over as something comes and goes, `Scoped` tells the parts inside what this one knows, `IsDrawn` whether there is anything to draw.
    private string Block(JsxElement root)
    {
        var scoped = Hooked("Scoped");
        var whole = Drawn(root, 8);
        foreach (var (test, drawn) in part.Earlier.Where(e => !Names(e.Test).Any(IsLeftOut)).Reverse())
        {
            _earlier = true;
            whole = $"{Truth(test)}\n            ? {Drawn(drawn, 12)}\n            : {whole.Replace("\n", "\n    ", StringComparison.Ordinal)}";
            _earlier = false;
        }

        return $"    /// <inheritdoc />\n    protected override Component? Render() =>\n        {(Hooked("IsDrawn") ? "!IsDrawn ? null : " : "")}{(Hooked("Outlet") ? $"Outlet(() => {(scoped ? $"Scoped({whole})" : whole)})" : scoped ? $"Scoped({whole})" : whole)};\n";
    }

    // What is written in it is what it is: `<DialogTrigger render={<Button />}>` is Ui.DialogTrigger[Ui.Button]. Words alone are in a plain button.
    private string AsWritten(string call, JsxElement element)
    {
        var (slot, look) = (Slot(Whole(element)), part.ClassOf.GetValueOrDefault(element));
        var more = Kids(element.Children, 8).Where(static k => k != "Children ?? []").ToList();
        return $"{call}(Kit.Written(Children{(tables.Pieces[Real(Name(element))].Around is { } around ? ", " + around : "")}), \"{slot}\"{(look is null ? "" : $", {Looks(element, look)}")}{string.Concat(more.Select(static k => ", " + k))})";
    }

    // An element as C#: what makes it, what its piece does to it, its slot, class and marks, and what is in it.
    private string Drawn(JsxElement element, int indent)
    {
        _within++;
        try
        {
            return Of(element, indent);
        }
        finally
        {
            _within--;
        }
    }

    private string Of(JsxElement element, int indent)
    {
        var name = Name(element);
        if (_row is not null && name.Split('.') is [var holder, var member] && _ofRow.Contains(holder))
        {
            return $"{_row}.{Pascal(holder)}.{Pascal(member)}"; // <itemConfig.icon />
        }

        var real = Real(name);
        if (tables.DrawnIn.ContainsKey(name) && !tables.Controls.Contains(name) && Hooked(name))
        {
            return name + "()"; // a piece of the same file that is no part of its own
        }

        if (name is "IconPlaceholder" || tables.Pieces.GetValueOrDefault(real) is { Tag: "svg" })
        {
            return Icon(name is "IconPlaceholder" ? element : (JsxElement)Attribute(element, "render")!);
        }

        if (tables.Nothing.Contains(name) || real.EndsWith(".Portal", StringComparison.Ordinal) || (real.EndsWith(".Positioner", StringComparison.Ordinal) && !Spreads(element)) || name.EndsWith(".Provider", StringComparison.Ordinal))
        {
            // No element of its own: the browser's top layer is where a popup is, and where it hangs is told to the popup.
            _place.AddRange(real.EndsWith(".Positioner", StringComparison.Ordinal) ? Own(element) : []);
            var several = element.Children.Count(static c => c is JsxElement or JsxExpressionContainer { Expression: not JsxEmptyExpression }) > 1;
            var inside = Kids(element.Children, several ? indent : indent - 4);
            var wraps = name.EndsWith("Portal", StringComparison.Ordinal) ? Call(real, "Portal") : null;
            return wraps is null ? inside is [var only] ? only : "Fragment" + List(inside, indent) : several ? wraps + "(" + List(inside, indent)[1..^1] + ")" : $"{wraps}({inside[0]})";
        }

        if (tables.Pieces.GetValueOrDefault(real) is { Tag: "render" } && ReferenceEquals(element, part.Main))
        {
            return AsWritten(Call(real, real.Split('.')[^1])!, element);
        }

        if (tables.Pieces.GetValueOrDefault(real) is { Tag: "" })
        {
            return "null";
        }

        if (tables.Pieces.GetValueOrDefault(real) is { Tag: null })
        {
            // Only whether what is in it shows: it has no element here.
            return $"Shows{real.Split('.')[^1]} ? {string.Join(", ", Kids(element.Children, indent - 4))} : null";
        }

        // `<InputGroupButton render={<ComboboxTrigger />} />`: the trigger is what is written in it.
        if (!_handed.Contains(element) && Attribute(element, "render") is JsxElement taker && tables.Parts.TryGetValue(Name(taker), out var takes) && takes.Main is { } opener
            && tables.Pieces.GetValueOrDefault(Real(Name(opener), takes)) is { Tag: "render" })
        {
            _handed.Add(element);
            return $"Ui.{Name(taker)}[{Of(element, indent)}]";
        }

        var written = Whole(element);
        var piece = real.Split('.')[^1];
        // `<ComboboxPrimitive.Input render={<InputGroupInput />} {...props} />`: the browser's control, made by hand with all it does, as that part draws it.
        if (Attribute(element, "render") is JsxElement control && tables.Controls.Contains(Name(control)) && Over(tables.Parts[Name(control)], tables) is { Main: { } drawnBy } theirs)
        {
            return $"Frame({Call(real, piece)}(), \"{Slot([.. drawnBy.OpeningElement.Attributes, .. theirs.Over])}\", \"{theirs.ClassOf[drawnBy]}\")";
        }

        var made = _control && Spreads(element) ? "control" + (tables.Pieces.GetValueOrDefault(real)?.Role is { } role ? $".Role(\"{role}\")" : "") + Styled(element) : Made(element, real);
        var self = tables.Parts.ContainsKey(name) && (Spreads(element) || tables.DrawnIn.ContainsKey(own.Name)) && Hooked(name) ? name : null;
        if (self is not null && tables.Hand.IsBare("Ui" + name))
        {
            // It has no element of its own to say anything of: `<Dialog {...props}>`.
            return $"{self}({made}){List(Kids(element.Children, indent), indent)}";
        }

        // A control is handed over with all it does.
        var call = _control && Spreads(element) ? null : self ?? (!_earlier && char.IsLower(name[0]) && Spreads(element) && Hooked("Root") ? "Root" : null)
            // `ref={carouselRef}`: what React's library is handed the element for, by hand under the ref's name.
            ?? (char.IsLower(name[0]) && Attribute(element, "ref") is Identifier { Name: var handle } && Hooked(Pascal(handle)) ? Pascal(handle) : null) ?? (real.Contains('.', StringComparison.Ordinal) ? Call(real, piece) : null);
        var look = part.ClassOf.GetValueOrDefault(element) ?? (Attribute(element, "render") is JsxElement drawn ? part.ClassOf.GetValueOrDefault(drawn) : null);
        var looks = look is null ? null : Looks(element, look);
        var (slot, marks) = (Slot(written), Marks(written).ToList());
        if (self is not null)
        {
            made = $"{call}({made})";
        }
        else if (call is not null)
        {
            var own = Own(element).Concat(_place).Select(static p => $"{p.Name}: {p.Value}").ToList();
            if (_index is not null)
            {
                own.Insert(0, _index);
            }

            _place.Clear();
            // An input begins with what it holds and a form with what it is over, so by hand.
            made = $"{call}({string.Join(", ", made is "Markup.Input" or "Markup.Form" || made.StartsWith("Markup.Input.", StringComparison.Ordinal) ? own : own.Prepend(made))})";
        }

        var (spread, classed) = (Spreads(element) || (Attribute(element, "render") is JsxElement r && Spreads(r)), IsClassed(element) || (Spreads(element) && !part.Defaults.ContainsKey("className")));
        string start;
        if (_control && spread)
        {
            start = $"Kit.Part({string.Join(", ", new[] { made, slot is null ? "null" : $"\"{slot}\"", classed ? looks is null ? "Class" : $"Kit.Joined({looks}, Class, \" \")" : looks ?? "null" }.Concat(marks))})";
        }
        else if (self is not null && !spread && slot is null && looks is null && marks.Count == 0)
        {
            start = made; // a part of the kit's, with what is said of it by hand
        }
        else if (spread || call is not null)
        {
            start = $"{(!spread ? "Kit.Part" : classed ? "Box" : "Frame")}({string.Join(", ", new[] { made, slot is null ? "null" : $"\"{slot}\"", looks ?? "null" }.Concat(marks))})";
        }
        else
        {
            start = made + (looks is null ? classed ? ".Class(Class)" : "" : classed ? $".Class({looks}, Class)" : $".Class({looks})")
                    + (slot is null && marks.Count == 0 ? "" : marks.Count == 0 ? $".Data(\"slot\", \"{slot}\")" : $".Data(Pairs.Of({string.Join(", ", slot is null ? marks : marks.Prepend($"(\"slot\", \"{slot}\")"))}))");
        }

        var kids = Kids(element.Children is { Count: > 0 } ? element.Children : Attribute(element, "render") is JsxElement { Children: var its } ? its : element.Children, indent);
        var whole = start + (kids.Count == 0 ? spread && !_element && !_control && !made.StartsWith("Input(", StringComparison.Ordinal) && !made.Contains("Markup.Img", StringComparison.Ordinal) ? $"[{Inside()}]" : _control && spread && !ReferenceEquals(element, part.Root) ? "[Children ?? []]" : "" : List(kids, indent));
        if (kids.Count == 0 && Hooked("In" + piece))
        {
            whole += $"[In{piece}({_index})]"; // what Base UI draws in it
        }

        return (call is not null || self is not null) && Hooked("Shows" + piece) ? $"Shows{piece} ? {whole} : null" : whole;
    }

    // The element before anything is said of it: a tag, a part of the kit, or what `render` hands over.
    private string Made(JsxElement element, string real)
    {
        if (!_handed.Contains(element) && Attribute(element, "render") is JsxElement drawn)
        {
            return Made(drawn, Real(Name(drawn)));
        }

        var name = Name(element);
        string made;
        if (tables.Parts.TryGetValue(name, out var kit))
        {
            made = "Ui." + name + string.Concat(element.OpeningElement.Attributes.OfType<JsxAttribute>().Select(a => Step(kit, a)));
        }
        else if (char.IsLower(name[0]))
        {
            made = "Markup." + Pascal(name);
        }
        else if (name.StartsWith("RechartsPrimitive.", StringComparison.Ordinal))
        {
            // recharts' own part, which Rask.Core has under the same name.
            return "Chart." + name["RechartsPrimitive.".Length..] + string.Concat(Attributes(element).Select(a => $".{Pascal(a.Name)}({Value(a.Value!)})"));
        }
        else
        {
            var piece = tables.Pieces.GetValueOrDefault(real) is { Tag: not null } known ? known : throw new NotSupportedException($"draws {real}, which has no line in Pieces");
            made = "Markup." + Pascal(piece.Tag!) + (piece.Role is { } role ? $".Role(\"{role}\")" : "");
        }

        if (tables.Parts.ContainsKey(name))
        {
            return made + Styled(element);
        }

        if (Text(Attribute(element, "role")) is { } said)
        {
            made += $".Role(\"{said}\")";
        }

        made += Styled(element);
        return Names(element.OpeningElement.Attributes).ToList() is { Count: > 0 } names ? made + $".Aria(Pairs.Of({string.Join(", ", names)}))" : made;
    }

    // `style={{ "--gap": spacing }}`
    private string Styled(JsxElement element) => Attribute(element, "style") is ObjectExpression { Properties: var rules }
        ? $".Style({string.Join(" + \";\" + ", rules.OfType<Property>().Select(r => Value(r.Value) is ['"', .. var word, '"'] ? $"\"{Rule(r)}:{word}\"" : $"\"{Rule(r)}:\" + ({Value(r.Value)})")).Replace("\" + \";\" + \"", ";", StringComparison.Ordinal)})" : "";

    private static string Rule(Property said) => Key(said).StartsWith("--", StringComparison.Ordinal) ? Key(said) : Kebab(Key(said));

    private string Step(Part kit, JsxAttribute attribute)
    {
        var name = ((JsxIdentifier)attribute.Name).Name;
        var value = attribute.Value is JsxExpressionContainer { Expression: var inner } ? inner : attribute.Value;
        if (name is "className" or "data-slot" or "style" or "render" or "key" || name.StartsWith("data-", StringComparison.Ordinal) || value is Identifier { Name: var never } && IsLeftOut(never))
        {
            return "";
        }

        if (kit.Choices().FirstOrDefault(c => c.Name == name) is { } axis && Text(value) is { } chosen)
        {
            return chosen == axis.Default ? "" : "." + Pascal(chosen);
        }

        // One of its own choices handed on: `variant={variant}`.
        if (kit.Choices().FirstOrDefault(c => c.Name == name) is { } to && value is Identifier { Name: var prop } && part.Choices().FirstOrDefault(c => c.Name == prop) is { } from)
        {
            return $".{Pascal(name)}({Pascal(prop)} switch {{ {string.Join(", ", from.Values.Where(v => v.Value != from.Default).Select(v => $"Ui.{Owner(prop)}{Pascal(prop)}.{Pascal(v.Value)} => {To(v.Value)}"))}, _ => {To(from.Default!)} }})";

            string To(string word) => word == to.Default ? "null" : $"Ui.{kit.Name}{Pascal(name)}.{Pascal(word)}";
        }

        if (value is not null && IsTruth(value))
        {
            return $".{Pascal(name)}({Truth(value)})"; // its own preset may be the other one
        }

        return value is Identifier { Name: var given } && tables.Hand.Has(_type, Pascal(given)) ? $".{Pascal(name)}({Pascal(given)})" : $".{Pascal(name)}({Typed(value!)})";
    }

    private static string? Call(string real, string piece, HandCode hand, bool own) => own ? piece : hand.Has(real.Split('.')[0], piece) ? real.Split('.')[0] + "." + piece : null;

    private string? Call(string real, string piece) => Call(real, piece, tables.Hand, Hooked(piece));

    private string Icon(JsxElement element)
    {
        var icon = "Lucide." + tables.IconName(Text(Attribute(element, "lucide"))!);
        return icon + (part.ClassOf.TryGetValue(element, out var look) ? $".Class({Looks(element, look)})" : "") + string.Concat(Attributes(element).Where(static a => a.Name.StartsWith("data-", StringComparison.Ordinal)).Select(a => $".Data(\"{a.Name[5..]}\", {Value(a.Value!)})"));
    }

    // ---- What is said of an element ----------------------------------------------------------------------------------------------

    private static IEnumerable<(string Name, Node? Value)> Attributes(JsxElement element) => Attributes(element.OpeningElement.Attributes);

    // Said twice, the last one holds.
    private static IEnumerable<(string Name, Node? Value)> Attributes(IEnumerable<Node> attributes) =>
        Each(attributes).GroupBy(static a => a.Name).Select(static g => g.Last());

    private static IEnumerable<(string Name, Node? Value)> Each(IEnumerable<Node> attributes) =>
        attributes.OfType<JsxAttribute>().Where(static a => a.Name is JsxIdentifier).Select(static a => (((JsxIdentifier)a.Name).Name, a.Value is JsxExpressionContainer { Expression: var inner } ? inner : (Node?)a.Value));

    // The element's attributes and, over them, those of what it is drawn with.
    private List<Node> Whole(JsxElement element) =>
        [.. element.OpeningElement.Attributes, .. Attribute(element, "render") is JsxElement drawn ? drawn.OpeningElement.Attributes.Where(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } && (n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal))) : [], .. ReferenceEquals(element, part.Main) ? part.Over : []];

    private static Node? Of(IEnumerable<Node> written, string name) => Attributes(written).LastOrDefault(a => a.Name == name).Value;

    private static string? Slot(IEnumerable<Node> written) => Text(Of(written, "data-slot"));

    private IEnumerable<string> Marks(IEnumerable<Node> written) => Attributes(written).Where(static a => a.Name.StartsWith("data-", StringComparison.Ordinal) && a.Name != "data-slot").Select(a => Pair(a.Name[5..], a.Value)).OfType<string>();

    private IEnumerable<string> Names(IEnumerable<Node> written) => Attributes(written).Where(static a => a.Name.StartsWith("aria-", StringComparison.Ordinal)).Select(a => Pair(a.Name[5..], a.Value)).OfType<string>();

    // ("size", …), or a pair that is there only when it has something to say.
    private string? Pair(string name, Node? value) => value switch
    {
        null => $"(\"{name}\", \"true\")",
        // `copied ? "Copied" : "Copy"`: what it says until the browser, which alone knows, says the other.
        ConditionalExpression { Test: Identifier { Name: var browsers }, Alternate: var until } when IsLeftOut(browsers) => Pair(name, until),
        _ when Names(value).Any(IsLeftOut) => null,
        // `context.variant || variant`: what the parts around it say is handed over; `context.spacing` alone is said by hand.
        LogicalExpression { Operator: Acornima.Operator.LogicalOr, Left: MemberExpression { Object: Identifier { Name: "context" } }, Right: var fallback } => Pair(name, fallback),
        MemberExpression { Object: Identifier { Name: "context" } } => null,
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: Identifier { Name: "undefined" } or UnaryExpression { Operator: Acornima.Operator.Void } } => $"Pairs.When({Truth(test)}, \"{name}\", {Value(yes)})",
        // `data-wrap={wrap || undefined}`: there or not.
        LogicalExpression { Operator: Acornima.Operator.LogicalOr, Left: var there, Right: Identifier { Name: "undefined" } or UnaryExpression { Operator: Acornima.Operator.Void } } => $"Pairs.When({Truth(there)}, \"{name}\", \"true\")",
        Identifier { Name: var told } when IsTold(told) => $"(\"{name}\", {Pascal(told)} ? \"true\" : \"false\")",
        Identifier { Name: var prop } when IsTruth(value) && part.Truths.GetValueOrDefault(prop) is null => $"Pairs.When({Truth(value)}, \"{name}\", \"true\")",
        _ when IsTruth(value) => $"(\"{name}\", {Truth(value)} ? \"true\" : \"false\")",
        Identifier { Name: var prop } when !part.Defaults.ContainsKey(prop) && !Hooked(Pascal(prop)) => throw new NotSupportedException($"says data-{name} by {prop}, which is no prop"),
        Identifier { Name: var prop } when part.Numbers.GetValueOrDefault(prop) is { } number => $"(\"{name}\", ({Pascal(prop)} ?? {number}).ToString(CultureInfo.InvariantCulture))",
        _ => $"(\"{name}\", {Value(value)})",
    };

    private static IEnumerable<string> Names(Node node) => node is Identifier { Name: var name } ? [name] : node.ChildNodes.Where(static c => c is not null).SelectMany(static c => Names(c!));

    // What a piece is asked beside what every element takes, by name.
    private IEnumerable<(string Name, string Value)> Own(JsxElement element) => Attributes(element)
        .Where(a => !Written.Contains(a.Name) && !IsLeftOut(a.Name) && !a.Name.Contains('-', StringComparison.Ordinal) && a.Name is not "role" && !(a.Value is Identifier { Name: var same } && same == a.Name && Hooked(Pascal(same)) && !Places.ContainsKey(same)))
        .Select(a => (a.Name, a.Value is null ? "true" : IsTruth(a.Value) ? Truth(a.Value) : Typed(a.Value)));

    // As its own type, not as a word: a side is a side.
    private string Typed(Node value) => value is Identifier { Name: var name } && Place(name) is { } place ? place : Value(value);

    private string? Place(string prop) => Places.TryGetValue(prop, out var type) && part.Choices().All(c => c.Name != prop) ? part.Defaults.GetValueOrDefault(prop) is { } preset ? $"{Pascal(prop)} ?? {type}.{Pascal(preset)}" : Pascal(prop) : null;

    private string Looks(JsxElement element, string look)
    {
        var chosen = ReferenceEquals(element, part.Main) ? part.Axes.Select(axis => Switch(axis, "Look", value => axis.Values.First(v => v.Value == value).Classes)) : [];
        var forked = part.Forks.GetValueOrDefault(element)?.Select(f => $"({Truth(f.Test)} ? \"{f.Yes}\" : {(f.No is null ? "null" : $"\"{f.No}\"")})") ?? [];
        return Joined(string.Join(" + \" \" + ", chosen.Concat(forked).Prepend($"\"{look}\"")));
    }

    // "a" + " " + "b" is "a b".
    private static string Joined(string code) => code.Replace("\" + \" \" + \"", " ", StringComparison.Ordinal).Replace(" + \" \" + \"", " + \" ", StringComparison.Ordinal).Replace("\" + \" \" + ", " \" + ", StringComparison.Ordinal);

    private string Switch(Axis axis, string kind, Func<string, string> of)
    {
        var arms = axis.Values.Where(v => v.Value != axis.Default).Select(v => $"Ui.{Owner(axis.Name)}{Pascal(axis.Name)}.{Pascal(v.Value)} => \"{of(v.Value)}\"").Append($"_ => \"{of(axis.Default!)}\"").ToList();
        if (_control)
        {
            return $"({Pascal(axis.Name)} switch {{ {string.Join(", ", arms)} }})";
        }

        _choices[Pascal(axis.Name) + kind] = arms.Count > 2 ? $"{Pascal(axis.Name)} switch\n    {{\n        {string.Join(",\n        ", arms)},\n    }}" : $"{Pascal(axis.Name)} switch {{ {string.Join(", ", arms)} }}";
        return Pascal(axis.Name) + kind;
    }

    // Of `payload.map((item, index) => { const itemConfig = …; return … })`: the row, and what is worked out for it, which is a member of the row by hand.
    private string? _row;
    private readonly HashSet<string> _ofRow = new(StringComparer.Ordinal);

    private bool Spreads(JsxElement element) => ReferenceEquals(element, part.Main) || element.OpeningElement.Attributes.Any(static a => a is JsxSpreadAttribute { Argument: Identifier { Name: "props" } });

    private static bool IsClassed(JsxElement element) => Attribute(element, "className") switch
    {
        Identifier { Name: "className" } => true,
        // cn(toggleVariants({ variant, size, className }))
        CallExpression { Arguments: var given } => given.Any(static a => a is Identifier { Name: "className" } || (a is CallExpression { Arguments: [ObjectExpression { Properties: var said }] } && said.Any(static p => Key(p) == "className"))),
        _ => false,
    };

    // ---- What is in it -----------------------------------------------------------------------------------------------------------

    private List<string> Kids(IEnumerable<Node> children, int indent) => [.. children.Select(child => Kid(child, indent)).OfType<string>()];

    private string? Kid(Node child, int indent) => child switch
    {
        StringLiteral { Value: { Length: > 0 } alone } => tables.Spoken(alone),
        JsxText { Value: var words } => string.IsNullOrWhiteSpace(words) ? null : tables.Spoken(Regex.Replace(words, @"\s+", " ").Trim()),
        JsxExpressionContainer { Expression: JsxEmptyExpression } => null,
        JsxExpressionContainer { Expression: StringLiteral { Value: " " } } => "\" \"", // {" "}
        JsxExpressionContainer { Expression: var expression } => Kid(expression, indent),
        Identifier { Name: "children" } => Inside(),
        Identifier { Name: var given } when part.Given.ContainsKey(given) => Pascal(given),
        Identifier { Name: var left } when IsLeftOut(left) => null,
        // `copied ? <Check /> : <Copy />`: both are drawn, and the browser shows one.
        ConditionalExpression { Test: Identifier { Name: var browsers }, Consequent: JsxElement then, Alternate: JsxElement until } when IsLeftOut(browsers) && Hooked(Pascal(browsers)) => $".. {Pascal(browsers)}({Drawn(then, indent)}, {Drawn(until, indent)})",
        // `empty ? "\n" : children`, `typeof children === "string" ? children.split("\n") : children`: what is made of the children is by hand.
        ConditionalExpression { Alternate: Identifier { Name: "children" } } when Hooked("Inside") => Inside(),
        LogicalExpression { Left: Identifier { Name: var never } } when IsLeftOut(never) => null,
        // Array.from({ length: _values.length }, (_, index) => <Thumb key={index} />)
        CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Array" }, Property: Identifier { Name: "from" } },
            Arguments: [ObjectExpression { Properties: [Property { Value: MemberExpression { Object: Identifier { Name: var many } } }] }, ArrowFunctionExpression { Params: [_, Identifier { Name: var index }], Body: JsxElement each }] }
            when Hooked(Pascal(many.TrimStart('_'))) => Several(Pascal(many.TrimStart('_')), index, each, indent),
        LogicalExpression { Left: Identifier { Name: "children" }, Operator: Acornima.Operator.LogicalOr or Acornima.Operator.NullishCoalescing, Right: var own } => _element
            ? $".. Children is null ? [{Kid(own, indent)}] : base.RenderChildren()" : $"Children ?? [{Kid(own, indent)}]",
        CallExpression { Callee: MemberExpression { Object: var rows, Property: Identifier { Name: "map" } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var row }, ..], Body: BlockStatement { Body: var works } }] } when works[^1] is ReturnStatement { Argument: JsxElement each } => Rows(rows, row, works.SkipLast(1), each, indent),
        // `formatter && … ? formatter(…) : <>…</>`: what the page draws itself, by hand, else shadcn's.
        ConditionalExpression { Consequent: CallExpression { Callee: Identifier { Name: var pages } }, Alternate: var usual } when _row is not null && Hooked(Pascal(pages) + "Drawn") => $"{Pascal(pages)}Drawn({_row}) ?? {Kid(usual, indent)}",
        // `typeof item.value === "number" ? item.value.toLocaleString() : String(item.value)`
        ConditionalExpression { Test: BinaryExpression { Left: UnaryExpression { Operator: Acornima.Operator.TypeOf, Argument: var value } }, Consequent: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "toLocaleString" } } } } => $"Kit.Words({Value(value)})",
        LogicalExpression { Left: var first, Operator: Acornima.Operator.NullishCoalescing, Right: var otherwise } => $"{Value(first)} ?? {Value(otherwise)}",
        ChainExpression or MemberExpression => Value(child),
        LogicalExpression { Left: var test, Operator: Acornima.Operator.LogicalAnd, Right: var shown } => $"{Truth(test)} ? {Kid(shown, indent)} : null",
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: var no } => $"{Truth(test)} ? {Kid(yes, indent)} : {Kid(no, indent)}",
        NullLiteral => "null",
        JsxFragment { Children: var several } => "Fragment" + List(Kids(several, indent), indent),
        JsxElement element => (tables.Nothing.Contains(Name(element)) || tables.Pieces.GetValueOrDefault(Real(Name(element))) is { Tag: "" }) && (element.Children.Count == 0 || tables.Pieces.GetValueOrDefault(Real(Name(element))) is { Tag: "" }) ? null : Drawn(element, indent + 4),
        Identifier => Value(child),
        _ => throw new NotSupportedException($"holds {child.Type}"),
    };

    private string Rows(Node rows, string row, IEnumerable<Node> works, JsxElement each, int indent)
    {
        // `payload.filter((item) => item.type !== "none")`: the rows by hand are the ones that are drawn.
        var many = rows is CallExpression { Callee: MemberExpression { Object: Identifier { Name: var kept }, Property: Identifier { Name: "filter" } } } ? kept : rows is Identifier { Name: var all } ? all : throw new NotSupportedException("draws rows of what isn't known");
        if (!Hooked(Pascal(many)))
        {
            throw new NotSupportedException($"draws a row for each of {many}, which is not there by hand");
        }

        _row = row;
        _ofRow.UnionWith(works.OfType<VariableDeclaration>().SelectMany(static v => v.Declarations).Select(static d => ((Identifier)d.Id).Name));
        var drawn = Drawn(each, indent);
        _row = null;
        _ofRow.Clear();
        return $"{Pascal(many)}.Select({row} => (Component?){drawn})";
    }

    // item.name, itemConfig?.icon: a member of the row, or of what is worked out for it.
    private string? OfRow(Node node) => node switch
    {
        ChainExpression { Expression: var reached } => OfRow(reached),
        Identifier { Name: var worked } when _ofRow.Contains(worked) => $"{_row}.{Pascal(worked)}",
        Identifier { Name: var row } when row == _row => row,
        MemberExpression { Object: var of, Property: Identifier { Name: var member }, Computed: false } reached when OfRow(of) is { } known => $"{known}{(reached.Optional || of is Identifier { Name: var maybe } && _ofRow.Contains(maybe) ? "?" : "")}.{Pascal(member)}",
        _ => null,
    };

    private string Several(string many, string index, JsxElement each, int indent)
    {
        _index = index;
        var drawn = Drawn(each, indent + 4);
        _index = null;
        return $"Markup.Fragment[{many}.Select((_, {index}) => (Component?){drawn})]";
    }

    private string Inside() => Hooked("Inside") ? "Inside(Children ?? [])" : _element && _within == 0 ? ".. base.RenderChildren()" : "Children ?? []";

    private static string List(List<string> inside, int indent)
    {
        var line = string.Join(", ", inside);
        var pad = "\n" + new string(' ', indent);
        return inside.Count < 2 && !line.Contains('\n', StringComparison.Ordinal) || line.Length < 90 && !line.Contains('\n', StringComparison.Ordinal) ? $"[{line}]" : $"[{pad}    {string.Join("," + pad + "    ", inside)}{pad}]";
    }

    // ---- What a prop says --------------------------------------------------------------------------------------------------------

    private bool IsTruth(Node node) => node switch
    {
        Identifier { Name: var name } => IsTold(name) || part.Truths.ContainsKey(name) || (part.Defaults.ContainsKey(name) && Regex.IsMatch(Source, $@"\b{name}\?: boolean")),
        UnaryExpression { Operator: Acornima.Operator.LogicalNot } or BinaryExpression => true,
        BooleanLiteral => true,
        _ => false,
    };

    private string Truth(Node node) => node switch
    {
        BinaryExpression { Left: var there, Right: NullLiteral, Operator: Acornima.Operator.Inequality or Acornima.Operator.StrictInequality } when OfRow(there) is { } said => $"{said} is not null",
        _ when OfRow(node) is { } said => $"{said} is not null",
        BooleanLiteral { Value: var always } => always ? "true" : "false",
        Identifier { Name: "children" } => "Children is not null",
        Identifier { Name: var name } when IsTold(name) => Pascal(name),
        BinaryExpression { Left: Identifier { Name: var name }, Right: BooleanLiteral { Value: true }, Operator: Acornima.Operator.StrictEquality } when IsTold(name) => Pascal(name),
        Identifier { Name: var name } when part.Truths.GetValueOrDefault(name) == true => $"{Pascal(name)} != false",
        Identifier { Name: var name } when IsTruth(node) => $"{Pascal(name)} == true",
        Identifier { Name: var name } => $"{Pascal(name)} is not null",
        UnaryExpression { Operator: Acornima.Operator.LogicalNot, Argument: UnaryExpression { Operator: Acornima.Operator.LogicalNot, Argument: var twice } } => Truth(twice),
        UnaryExpression { Operator: Acornima.Operator.LogicalNot, Argument: var not } => $"!({Truth(not)})",
        BinaryExpression { Left: Identifier { Name: var name }, Right: var right, Operator: var how } when part.Choices().FirstOrDefault(c => c.Name == name) is { } axis && Text(right) is { } value =>
            $"{Pascal(name)} is {(how is Acornima.Operator.StrictInequality ? "not " : "")}{(value == axis.Default ? "null" : $"Ui.{Owner(name)}{Pascal(name)}.{Pascal(value)}")}",
        // What a person's half keeps under that name: `state === "collapsed"`.
        BinaryExpression { Left: Identifier { Name: var kept }, Right: var is_, Operator: var how } when Hooked(Pascal(kept)) && Text(is_) is { } word => $"{Pascal(kept)} is {(how is Acornima.Operator.StrictInequality ? "not " : "")}\"{word}\"",
        LogicalExpression { Left: var left, Right: var right, Operator: var how } => $"({Truth(left)} {(how is Acornima.Operator.LogicalAnd ? "&&" : "||")} {Truth(right)})",
        _ => throw new NotSupportedException($"asks {node.Type}"),
    };

    private string Value(Node node) => node switch
    {
        _ when OfRow(node) is { } said => said,
        _ when Text(node) is { } words => tables.Spoken(words),
        Identifier { Name: var name } when part.Words.TryGetValue(name, out var said) => Said(said),
        NumericLiteral { Raw: var raw } => raw,
        BooleanLiteral { Value: var truth } => truth ? "true" : "false",
        Identifier { Name: var name } when part.Choices().FirstOrDefault(c => c.Name == name) is { } axis => Switch(axis, "Name", static v => v),
        Identifier { Name: var name } when part.Defaults.GetValueOrDefault(name) is { } preset => $"{Pascal(name)} ?? {tables.Spoken(preset)}",
        Identifier { Name: var name } when part.Numbers.GetValueOrDefault(name) is { } number => $"{Pascal(name)} ?? {number}",
        Identifier { Name: var name } when part.Defaults.ContainsKey(name) || Hooked(Pascal(name)) => Pascal(name),
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: var no } => $"{Truth(test)} ? {Value(yes)} : {Value(no)}",
        _ => throw new NotSupportedException($"says {node.Type}"),
    };

    // `import { Dialog as SheetPrimitive } from "@base-ui/react/dialog"`: DialogPrimitive, whatever a file calls it.
    private string Real(string name) => Real(name, part);

    private static string Real(string name, Part part)
    {
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var called = dot < 0 ? name : name[..dot];
        return part.Imports.TryGetValue(called, out var real) ? real + "Primitive" + (dot < 0 ? ".Root" : name[dot..]) : name;
    }
}
