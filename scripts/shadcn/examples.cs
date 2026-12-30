// One of shadcn's examples, in C#: what its function returns is what Render returns, its state the properties a control binds to, its handlers
// lambdas, its <form> a form over a model with a property for each control. What it can't say in C# is a NotSupportedException that says why.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Acornima;
using Acornima.Ast;
using Acornima.Jsx;
using Acornima.Jsx.Ast;
using static Jsx;

// What a person decided about the parts, as generate.cs has it.
internal sealed record ExampleTables(
    IReadOnlyDictionary<string, Part> Parts, string[] Nothing, string[] Later, string[] Links, string[] Plain,
    IReadOnlyDictionary<string, string> InputTypes, Func<string, string> IconName, Func<string, bool> HasIcon);

// What stands in the class of an example, and what a page shows: Render's own expression where there is nothing else.
internal sealed record Example(string Class, string Shown);

internal sealed class ExampleTranslator(ExampleTables tables)
{
    // What the example takes from an icon package.
    private HashSet<string> drawnIcons = [];

    // The words of a list's row that chooses nothing: in C# they are what the select says while nothing is chosen.
    private readonly Dictionary<string, string> blank = [];

    // What it keeps, as the properties of the component it becomes, and the type of each by its name in the original.
    private readonly List<string> fields = [];
    private readonly Dictionary<string, string> kinds = [];

    private readonly Dictionary<string, string> states = [];

    // useState's pairs: setOpen sets open.
    private readonly Dictionary<string, string> setters = [];

    // Names that are a row of a list of objects.
    private readonly HashSet<string> records = [];

    // Other functions of the file that draw, and what they became.
    private readonly Dictionary<string, FunctionDeclaration> helpers = [];
    private readonly List<string> methods = [];

    // The controls of a form, as properties of its model.
    private readonly List<(string Id, string Property, string Type, string? Preset)> controls = [];
    private readonly List<string> nested = [];
    private string source = "";

    // A block of a page's text may speak of a name it doesn't declare.
    private bool loose;

    public Example Translate(string original)
    {
        source = original;
        var program = Parse(original);
        var functions = program.Body.Select(static n => n switch { ExportDefaultDeclaration e => (Shown: true, Node: (Node)e.Declaration), ExportNamedDeclaration { Declaration: { } d } => (true, d), _ => (false, n) })
            .Where(static f => f.Node is FunctionDeclaration).Select(static f => (f.Shown, Function: (FunctionDeclaration)f.Node)).ToList();
        var function = functions.Where(static f => f.Shown).ToList() is [var only] ? only.Function : throw new NotSupportedException("shows more than one function");
        foreach (var (_, helper) in functions.Where(f => f.Function != function))
        {
            helpers[helper.Id!.Name] = helper.Body.Body.LastOrDefault() is ReturnStatement { Argument: JsxElementOrFragment } ? helper : throw new NotSupportedException($"has a function of its own, {helper.Id.Name}");
        }

        drawnIcons = [.. program.Body.OfType<ImportDeclaration>().Where(static i => (string)i.Source.Value! is "lucide-react" or "@tabler/icons-react").SelectMany(static i => i.Specifiers).Select(static i => i.Local.Name)];
        foreach (Match state in Regex.Matches(original, @"const \[(\w+), (\w+)\]\s*=\s*React\.useState"))
        {
            setters[state.Groups[2].Value] = state.Groups[1].Value;
        }

        var before = new List<string>();
        var scope = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match pair in loose ? Regex.Matches(original, @"\b(selected|open|checked|value)=\{(\w+)\}\s+on\w+=\{(set\w+)\}") : Enumerable.Empty<Match>())
        {
            if (setters.TryAdd(pair.Groups[3].Value, pair.Groups[2].Value))
            {
                Keep(pair.Groups[2].Value, pair.Groups[1].Value switch { "selected" => "DateOnly?", "value" => "string?", _ => "bool" });
                scope[pair.Groups[2].Value] = states[pair.Groups[2].Value];
            }
        }

        foreach (var declared in program.Body.Select(static n => n is ExportNamedDeclaration { Declaration: VariableDeclaration data } ? data : n).Concat(function.Body.Body.SkipLast(1))
                     .Where(static n => n is not (ImportDeclaration or ExportDefaultDeclaration or ExportNamedDeclaration or FunctionDeclaration or Directive)))
        {
            Declare(declared, scope, before);
        }

        var markup = function.Body.Body.LastOrDefault() is ReturnStatement { Argument: JsxElementOrFragment returned } ? Whole(returned, 0, scope) : throw new NotSupportedException("returns no element");
        var render = before.Count == 0
            ? $"protected override Component? Render() =>\n    {Indented(markup, 4)};"
            : $"protected override Component? Render()\n{{\n    {Indented(string.Join('\n', before), 4)}\n\n    return {Indented(markup, 4)};\n}}";
        if (controls.Count > 0)
        {
            fields.Insert(0, "private readonly Answers _answers = new();");
            nested.Add("private sealed class Answers\n{\n" + string.Join("\n\n", controls.Select(static c => $"    public {c.Type} {c.Property} {{ get; set; }}{(c.Preset is null ? "" : $" = {c.Preset};")}")) + "\n}");
        }

        if (fields.Count + methods.Count + nested.Count == 0)
        {
            return new Example(render, before.Count == 0 ? markup : string.Join('\n', before) + "\n\nreturn " + markup + ";");
        }

        var whole = string.Join("\n\n", new[] { string.Join('\n', fields), render }.Concat(methods).Concat(nested).Where(static p => p.Length > 0));
        return new Example(whole, whole);
    }

    // A block of the text: a function, or its body, or only what it returns, over names the text around it speaks of.
    public string Block(string code)
    {
        loose = true;
        var bare = Regex.Replace(code, @"^import (?:[^;`]*?) from ""[^""]*""\n?|^import ""[^""]*""\n?|^""use client""\n?|^;(?=<)", static m => m.Value.Contains("lucide", StringComparison.Ordinal) ? m.Value : "", RegexOptions.Multiline).Trim();
        if (!Regex.IsMatch(bare, @"^(?:export )?(?:default )?(?:export default )?function ", RegexOptions.Multiline))
        {
            var at = Regex.Match(bare, @"^return \(|^<", RegexOptions.Multiline);
            bare = at.Value == "<" ? $"export function Block() {{\n{bare[..at.Index]}\nreturn (<>{bare[at.Index..]}</>)\n}}" : $"export function Block() {{\n{bare}\n}}";
        }

        return Translate(bare).Shown;
    }

    private void Declare(Node declared, Dictionary<string, string> scope, List<string> before)
    {
        switch (declared)
        {
            case VariableDeclaration { Declarations: [{ Id: ArrayPattern { Elements: [Identifier { Name: var state }, ..] }, Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useState" } }, Arguments: var starts } }] }:
                State(state, starts.Count == 0 ? null : starts[0], scope);
                return;
            // On a phone the sidebar and a menu are as they need to be there without being told.
            case VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: Identifier { Name: "useSidebar" } } }] }:
            // if (!row) return null: C# says by its type that there is one.
            case IfStatement { Consequent: BlockStatement { Body: [ReturnStatement { Argument: NullLiteral }] } }:
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } word }, Init: { } text }] } when Text(text) is not null:
                scope[word] = Value(text, scope);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } anchor }, Init: CallExpression { Callee: Identifier { Name: "useComboboxAnchor" } } }] }:
                scope[anchor] = ""; // the list hangs from its own box
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: ArrowFunctionExpression made }] }:
                Local(name, made, scope, before);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: ObjectExpression { Properties: var parts } }] } when helpers.Count > 0:
                foreach (var part in parts)
                {
                    scope[$"{name}.{Key(part)}"] = Record(Key(part), ((Property)part).Value);
                }

                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: { } data }] }:
                if (data is ArrayExpression { Elements: [ObjectExpression first, ..] rows } && Blank(first) is { } nothingChosen)
                {
                    blank[name] = nothingChosen;
                    if (rows.Any(static r => r is SpreadElement))
                    {
                        scope[name] = name; // only handed to the select, which reads the items written in it
                        return;
                    }
                }

                var list = Listed(data, scope) ?? (data is ArrayExpression ? throw new NotSupportedException("has logic") : Value(data, scope));
                before.Add((list.StartsWith('[') ? $"string[] {name} = {list}" : $"var {name} = {list}") + ";");
                scope[name] = name;
                return;
            default:
                throw new NotSupportedException("has logic");
        }
    }

    // const [open, setOpen] = React.useState(false): what the control binds to.
    private void State(string state, Node? starts, Dictionary<string, string> scope)
    {
        var said = Regex.Match(source, $@"\[{state}, \w+\]\s*=\s*React\.useState<((?:[^<>]|<[^<>]*>)*)>\(").Groups[1].Value;
        if (starts is ObjectExpression { Properties: var several } && said.Length == 0)
        {
            foreach (var each in several)
            {
                Keep($"{state}.{Key(each)}", "", ((Property)each).Value);
            }

            return;
        }

        Keep(state, said, starts);

        void Keep(string key, string typed, Node? begins)
        {
            var type = typed.Contains("DateRange", StringComparison.Ordinal) ? "DateRange?" : typed.Contains("Date", StringComparison.Ordinal) || begins is NewExpression { Callee: Identifier { Name: "Date" } } ? "DateOnly?"
                : typed.Contains("Set<string>", StringComparison.Ordinal) ? "HashSet<string>" : typed == "string[]" ? "List<string>"
                : begins switch
                {
                    BooleanLiteral => "bool",
                    NumericLiteral { Raw: var raw } => raw.Contains('.', StringComparison.Ordinal) ? "double" : "int",
                    ArrayExpression { Elements: [NumericLiteral, ..] all } => all.Any(static n => ((NumericLiteral)n!).Raw.Contains('.', StringComparison.Ordinal)) ? "double[]" : "int[]",
                    MemberExpression { Object: Identifier { Name: var of }, Computed: true } when kinds.TryGetValue(of, out var rows) => rows.TrimEnd('[', ']'),
                    _ => Text(begins) is not null ? "string" : throw new NotSupportedException("keeps " + (begins?.TypeText ?? "nothing known")),
                };
            var value = begins is null or BooleanLiteral { Value: false } or Identifier { Name: "undefined" } ? "" : $" = {Value(begins, scope)};";
            this.Keep(key, type, value);
            scope[key] = states[key];
        }
    }

    // A property: that is what binds. One called as a tag or a part of the code is would hide it.
    private void Keep(string key, string type, string value = "")
    {
        var plainly = string.Concat(key.Split('.').Select(Pascal));
        var field = plainly is "Label" or "Progress" or "Date" or "Code" ? "Chosen" + plainly : plainly;
        fields.Add($"private {type} {field} {{ get; set; }}{value}");
        states[key] = field;
        kinds[key] = type;
    }

    // A function inside the function: a local one here.
    private void Local(string name, ArrowFunctionExpression made, Dictionary<string, string> scope, List<string> before)
    {
        var typed = Regex.Match(source, $@"const {name} = \(([^)]*)\) =>").Groups[1].Value;
        var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal);
        var takes = new List<string>();
        foreach (Match one in Regex.Matches(typed, @"(\w+): (\w+)"))
        {
            var type = one.Groups[2].Value switch { "boolean" => "bool", "string" => "string", "number" => "int", var own => throw new NotSupportedException($"has a type of its own, {own}") };
            var called = one.Groups[1].Value is "checked" ? "on" : one.Groups[1].Value;
            inner[one.Groups[1].Value] = called;
            kinds[one.Groups[1].Value] = type;
            takes.Add($"{type} {called}");
        }

        scope[name] = Pascal(name);
        methods.Add($"private void {Pascal(name)}({string.Join(", ", takes)})\n{{\n{Statements(made.Body is BlockStatement { Body: var body } ? body : throw new NotSupportedException("has logic"), inner, 4)}\n}}");
    }

    private string Statements(IEnumerable<Node> body, Dictionary<string, string> scope, int indent)
    {
        var pad = new string(' ', indent);
        return string.Join('\n', body.Select(one => one switch
        {
            BlockStatement { Body: var all } => Statements(all, scope, indent),
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var set }, Arguments: [var to] } } when setters.TryGetValue(set, out var state) && scope.TryGetValue(state, out var field) => $"{pad}{field} = {Value(to, scope)};",
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var set } } } when setters.TryGetValue(set, out var state) && !scope.ContainsKey(state) => "", // state no control of Rask's needs
            ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: "add" or "delete" } does }, Arguments: [var which] } } when scope.ContainsKey(of) =>
                $"{pad}{scope[of]}.{(does.Name == "add" ? "Add" : "Remove")}({Value(which, scope)});",
            VariableDeclaration { Declarations: [{ Id: Identifier { Name: var name }, Init: { } init }] } => Local(name, init),
            IfStatement { Test: var test, Consequent: var then, Alternate: var otherwise } =>
                $"{pad}if ({Truth(test, scope)})\n{pad}{{\n{Statements([then], scope, indent + 4)}\n{pad}}}" + (otherwise is null ? "" : $"\n{pad}else\n{pad}{{\n{Statements([otherwise], scope, indent + 4)}\n{pad}}}"),
            _ => throw new NotSupportedException("has logic"),
        }).Where(static line => line.Length > 0));

        string Local(string name, Node init)
        {
            var value = Value(init, scope);
            scope[name] = name;
            return init is NewExpression { Callee: Identifier { Name: "Set" } } ? $"{pad}HashSet<string> {name} = {value};" : $"{pad}var {name} = {value};";
        }
    }

    // onClick={() => setOpen(true)}, onCheckedChange={(checked) => row(id, checked === true)}, onCheckedChange={all}
    private string Handler(Node? handler, Dictionary<string, string> scope)
    {
        if (handler is Identifier { Name: var named })
        {
            return scope.TryGetValue(named, out var method) ? method : throw new NotSupportedException($"calls {named}");
        }

        var arrow = (ArrowFunctionExpression)handler!;
        var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal);
        var takes = "()";
        if (arrow.Params is [Identifier { Name: var given }])
        {
            takes = inner[given] = given is "checked" ? "on" : given;
            kinds[given] = "bool";
        }

        if (arrow.Body is CallExpression { Callee: Identifier { Name: var called }, Arguments: var with } && !setters.ContainsKey(called) && scope.TryGetValue(called, out var own))
        {
            // checked === true: in C# it is one or the other
            return $"{takes} => {own}({string.Join(", ", with.Select(a => Value(a is BinaryExpression { Operator: Operator.StrictEquality, Left: var left, Right: BooleanLiteral { Value: true } } ? left : a, inner)))})";
        }

        var body = Statements(arrow.Body is BlockStatement { Body: var all } ? all : [new NonSpecialExpressionStatement((Expression)arrow.Body)], inner, 4);
        return body.Contains('\n', StringComparison.Ordinal) ? $"{takes} =>\n{{\n{body}\n}}" : $"{takes} => {{ {body.Trim()} }}";
    }

    // value={x} onValueChange={setX}: a binding, and what else the handler does comes after it.
    private void Bindings(string name, List<JsxNode> attributes, Dictionary<string, string> scope, StringBuilder chain)
    {
        var hears = Named("onOpenChange", "onValueChange", "onCheckedChange", "onSelect", name == "InputOTP" ? "onChange" : "");
        if (hears is null || Named("open", "value", "checked", "selected") is not { Value: JsxExpressionContainer { Expression: var kept } } holds)
        {
            Answered(name, attributes, chain);
            return;
        }

        // value={[one]} of a group that takes one answer.
        var state = kept switch { LogicalExpression { Left: Identifier { Name: var n } } => n, ArrayExpression { Elements: [Identifier { Name: var n }] } => n, Identifier { Name: var n } => n, MemberExpression { Object: Identifier { Name: var o }, Property: Identifier { Name: var p } } => o + "." + p, _ => "" };
        if (!scope.TryGetValue(state, out var field) || !fields.Exists(f => f.Contains($" {field} {{", StringComparison.Ordinal)))
        {
            return;
        }

        var handler = (hears.Value as JsxExpressionContainer)?.Expression;
        attributes.RemoveAll(a => ReferenceEquals(a, hears) || ReferenceEquals(a, holds));
        if (((JsxIdentifier)hears.Name).Name == "onOpenChange" && !name.StartsWith("Collapsible", StringComparison.Ordinal) && !name.StartsWith("Sidebar", StringComparison.Ordinal))
        {
            // What opens over the page says when it has: a dialog that it was closed, anything else either.
            chain.Append(name.EndsWith("Dialog", StringComparison.Ordinal) || name is "Sheet" or "Drawer" ? $".Open({field}).OnClose(() => {{ {field} = false; }})" : $".Open({field}).OnOpenChange(open => {{ {field} = open; }})");
            return;
        }

        chain.Append(CultureInfo.InvariantCulture, $".Bind(() => {field})");
        if (kinds.GetValueOrDefault(state) is "int" or "double" or "int[]" or "double[]")
        {
            chain.Append(".Live()"); // as it moves, which is when onValueChange runs
        }

        if (handler is ArrowFunctionExpression { Body: BlockStatement { Body: var does } })
        {
            var rest = does.Where(one => !Sets(one, state)).ToList();
            if (rest.Count > 0)
            {
                chain.Append(CultureInfo.InvariantCulture, $".AfterBind(_ => {{ {Statements(rest, new Dictionary<string, string>(scope, StringComparer.Ordinal), 0).Replace("\n", " ", StringComparison.Ordinal)} }})");
            }
        }

        bool Sets(Node node, string which) => node is ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var set } } } ? setters.GetValueOrDefault(set) == which
            : node is IfStatement { Consequent: BlockStatement { Body: [var one] } } && Sets(one, which);

        JsxAttribute? Named(params string[] any) => attributes.OfType<JsxAttribute>().FirstOrDefault(a => a.Name is JsxIdentifier { Name: var n } && any.Contains(n));
    }

    // A control inside a <form> has a property of the form's model.
    private void Answered(string name, List<JsxNode> attributes, StringBuilder chain)
    {
        if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "id" }) is not { } id || controls.FirstOrDefault(c => c.Id == Text(id.Value) && name is "Input" or "Textarea" or "Checkbox" or "Switch") is not { Property: { } property })
        {
            return;
        }

        chain.Append(CultureInfo.InvariantCulture, $".Bind(() => _answers.{property})");
        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "defaultValue" or "defaultChecked" or "required" or "name" } });
    }

    // The model of a <form>: a property for each control that has a label, called as the label says.
    private string Model(JsxElement form)
    {
        var inside = new List<JsxElement>();
        Walk(form, inside);
        foreach (var label in inside.Where(static e => Name(e) is "FieldLabel" or "Label"))
        {
            var id = Text(Attribute(label, "htmlFor"));
            var words = string.Concat(label.Children.OfType<JsxText>().Select(static t => t.Value)).Trim();
            if (id is null || inside.FirstOrDefault(e => Text(Attribute(e, "id")) == id) is not { } control || Name(control) is not ("Input" or "Textarea" or "Checkbox" or "Switch"))
            {
                continue;
            }

            var has = control.OpeningElement.Attributes.OfType<JsxAttribute>().Select(static a => ((JsxIdentifier)a.Name).Name).ToHashSet(StringComparer.Ordinal);
            var property = string.Concat(words.Split(' ').Select(static w => char.ToUpperInvariant(w[0]) + w[1..]));
            controls.Add(Name(control) is "Checkbox" or "Switch"
                ? (id, property, "bool", has.Contains("defaultChecked") ? "true" : null)
                : Text(Attribute(control, "defaultValue")) is { } preset ? (id, property, "string", Said(preset))
                : has.Contains("required") ? (id, property, "string", "\"\"") : (id, property, "string?", null));
        }

        return controls.Count > 0 ? "_answers" : throw new NotSupportedException("is a form with no control that has a label");
    }

    // A step whose choice is only known as the example runs.
    private string Chosen(string element, string prop, string given)
    {
        var part = tables.Parts.GetValueOrDefault(element);
        if (part?.Choices().FirstOrDefault(a => a.Name == prop) is { } axis)
        {
            return $".{Pascal(prop)}({given} switch {{ {string.Join(", ", axis.Values.Where(v => v.Value != axis.Default).Select(v => $"\"{v.Value}\" => Ui.{element}{Pascal(prop)}.{Pascal(v.Value)}"))}, _ => null }})";
        }

        return prop is "side" ? $".Side({given} switch {{ \"left\" => Ui.Side.Left, \"top\" => Ui.Side.Top, \"right\" => Ui.Side.Right, _ => Ui.Side.Bottom }})" : throw new NotSupportedException($"{prop} is an expression");
    }

    // Another function of the file that draws, as a method of the component. What it is given it finds where it stands.
    private string Helper(FunctionDeclaration helper, List<JsxNode> given, Dictionary<string, string> scope, int indent)
    {
        var name = helper.Id!.Name;
        if (helper.Params is not [ObjectPattern { Properties: var takes }] || takes.Any(static t => t is RestElement))
        {
            throw new NotSupportedException($"has a component of its own that takes any prop, {name}");
        }

        var inner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var argument in given.OfType<JsxAttribute>())
        {
            var prop = ((JsxIdentifier)argument.Name).Name;
            inner[prop] = Value(argument.Value is JsxExpressionContainer { Expression: var e } ? e : argument.Value!, scope);
            kinds[prop] = kinds.GetValueOrDefault(inner[prop], "");
        }

        var before = new List<string>();
        foreach (var declared in helper.Body.Body.SkipLast(1))
        {
            Declare(declared, inner, before);
        }

        var drawn = Whole((JsxElementOrFragment)((ReturnStatement)helper.Body.Body[^1]).Argument!, 0, inner);
        methods.Add($"private Component {name}() =>\n    {Indented(drawn, 4)};");
        return name + "()";
    }

    // teams: [{ name, logo, plan }]: a record for its rows, and the rows; by the name the page's data gives them.
    private string Record(string name, Node value)
    {
        var rows = value is ArrayExpression { Elements: var all } ? all.Cast<ObjectExpression>().ToList() : [(ObjectExpression)value];
        var field = Pascal(name);
        var type = Shape(field.EndsWith('s') ? field[..^1] : field, rows);
        var made = rows.Select(row => New(type, row)).ToList();
        if (value is ArrayExpression)
        {
            fields.Add($"private static {type}[] {field} =>\n[\n    {string.Join(",\n    ", made.Select(static m => "new" + m[m.IndexOf('(', StringComparison.Ordinal)..]))},\n];");
            kinds[field] = type + "[]";
            return field;
        }

        fields.Add($"private static {type} Current{field} => {made[0]};");
        return "Current" + field;

        string Shape(string called, List<ObjectExpression> from)
        {
            var keys = from.SelectMany(static r => r.Properties.Select(static p => Key(p))).Distinct(StringComparer.Ordinal).ToList();
            var takes = keys.Select(key =>
            {
                var held = from.SelectMany(r => r.Properties).Where(p => Key(p) == key).Select(static p => ((Property)p).Value).ToList();
                return held[0] switch
                {
                    ArrayExpression => $"{Shape(called + "Item", [.. held.SelectMany(static h => ((ArrayExpression)h).Elements).Cast<ObjectExpression>()])}[] {Pascal(key)}",
                    Identifier => $"LucideIcon {Pascal(key)}",
                    BooleanLiteral => $"bool {Pascal(key)} = false",
                    _ => $"string {Pascal(key)}",
                };
            }).ToList();
            nested.Add($"private sealed record {called}({string.Join(", ", takes.OrderBy(static t => t.EndsWith("= false", StringComparison.Ordinal)))});");
            return called;
        }

        string New(string of, ObjectExpression row) => $"new {of}({string.Join(", ", row.Properties.OrderBy(static p => ((Property)p).Value is BooleanLiteral).Select(p => ((Property)p).Value switch
        {
            ArrayExpression { Elements: var inner } => "[" + string.Join(", ", inner.Select(i => New(of + "Item", (ObjectExpression)i!) is var n ? "new" + n[n.IndexOf('(', StringComparison.Ordinal)..] : "")) + "]",
            BooleanLiteral { Raw: var on } => $"{Pascal(Key(p))}: {on}",
            var plain => Value(plain, new Dictionary<string, string>(StringComparer.Ordinal)),
        }))})";
    }

    // Whether a value is yes or no, as far as the example says.
    private bool IsTruth(Node node) => node switch
    {
        BooleanLiteral or NonUpdateUnaryExpression { Operator: Operator.LogicalNot } => true,
        BinaryExpression sum => sum is LogicalExpression || Sign(sum) is "==" or "!=" or "<" or ">",
        CallExpression { Callee: MemberExpression { Property: Identifier { Name: "has" or "includes" } } } => true,
        Identifier { Name: var name } => kinds.GetValueOrDefault(name) is "bool" || !kinds.ContainsKey(name),
        _ => false,
    };

    // A question as C# asks it: one of a value that may be missing asks whether it is there.
    private string Truth(Node node, Dictionary<string, string> scope) => IsTruth(node) ? Value(node, scope) : $"{Value(node, scope)} is not null";

    // { label: "Select a fruit", value: null }: the words, else null.
    private static string? Blank(Node? row) => row is ObjectExpression { Properties: var said } && said.Any(static p => Key(p) == "value" && ((Property)p).Value is NullLiteral) ? Text(((Property)said.First(static p => Key(p) == "label")).Value) : null;

    // [ "a", "b" ], [ { label: "A", value: "a" } ] and Array.from({ length: 50 }).map((_, i, a) => …)
    private string? Listed(Node data, Dictionary<string, string>? known = null)
    {
        var names = known ?? new Dictionary<string, string>(StringComparer.Ordinal);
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
            case CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Array" }, Property: Identifier { Name: "from" } }, Arguments: [ObjectExpression { Properties: [Property { Value: NumericLiteral { Raw: var many } }] }, ArrowFunctionExpression { Params: [_, Identifier { Name: var at }], Body: var each }] }:
                return $"Enumerable.Range(0, {many}).Select(i => {Value(each, new Dictionary<string, string>(names, StringComparer.Ordinal) { [at] = "i" })}).ToArray()";
            default:
                return null;
        }

        string Held(Node value) => value switch
        {
            BooleanLiteral or NumericLiteral => ((Literal)value).Raw,
            ArrayExpression => Listed(value) is { } inner ? inner.StartsWith('[') ? "new[] { " + inner[1..^1] + " }" : inner.Replace("\n", "\n    ", StringComparison.Ordinal) : throw new NotSupportedException("has lists in its list"),
            Identifier { Name: var drawn } when drawnIcons.Contains(drawn) => "Lucide." + tables.IconName(drawn),
            _ => Text(value) is { } text ? Said(Picture(text)) : throw new NotSupportedException("has a list of more than words"),
        };
    }

    // A picture from another address isn't copied and isn't asked for: ours stands in.
    private static string Picture(string address) => Regex.Match(address, @"\Ahttps://(github\.com/[\w-]+\.png|images\.unsplash\.com|avatar\.vercel\.sh)") is { Success: true } from ? from.Value.Contains("unsplash", StringComparison.Ordinal) ? "/img/picture.svg" : "/img/person.svg" : address;

    // A value of an example: words, a number, a name the list gives, and words with either in them.
    private string Value(Node node, Dictionary<string, string> scope) => node switch
    {
        ChainExpression { Expression: var reached } => Value(reached, scope),
        NonUpdateUnaryExpression { Operator: Operator.LogicalNot, Argument: var not } => IsTruth(not) ? "!" + Value(not, scope) : $"{Value(not, scope)} is null",
        Identifier { Name: "undefined" } or NullLiteral => "null",
        Identifier { Name: var icon } when drawnIcons.Contains(icon) => "Lucide." + tables.IconName(icon),
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [] } => "Clock.Today",
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [var written] } when Text(written) is { } day && DateOnly.TryParse(day, CultureInfo.InvariantCulture, out var on) => $"new DateOnly({on.Year}, {on.Month}, {on.Day})",
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [var year, var month, var inMonth] } => $"new DateOnly({Value(year, scope)}, {(month is NumericLiteral { Value: var number } ? (number + 1).ToString(CultureInfo.InvariantCulture) : Value(month, scope))}, {Value(inMonth, scope)})",
        NewExpression { Callee: Identifier { Name: "Set" }, Arguments: var held } => held is [ArrayExpression { Elements: var first }] ? "[" + string.Join(", ", first.Select(e => Value(e!, scope))) + "]" : held is [var from] ? $"[.. {Value(from, scope)}]" : "[]",
        ArrayExpression { Elements: var values } => "[" + string.Join(", ", values.Select(e => Value(e!, scope))) + "]",
        ObjectExpression { Properties: [Property from, Property to] } when Key(from) == "from" && Key(to) == "to" => $"DateRange.Create({Value(from.Value, scope)}, {Value(to.Value, scope)})",
        CallExpression { Callee: MemberExpression { Object: var date, Property: Identifier { Name: "getFullYear" or "getMonth" } part }, Arguments: [] } => $"{Value(date, scope)}.{part.Name[3..].Replace("Full", "", StringComparison.Ordinal)}",
        CallExpression { Callee: Identifier { Name: "addDays" }, Arguments: [var since, var days] } => $"{Value(since, scope)}.AddDays({Value(days, scope)})",
        // A day as its reader writes one, whatever pattern the example asks date-fns for.
        CallExpression { Callee: Identifier { Name: "format" }, Arguments: [var shown, ..] } => $"$\"{{{Value(shown, scope)}:D}}\"",
        CallExpression { Callee: MemberExpression { Object: var shown, Property: Identifier { Name: "toLocaleDateString" } } } => $"$\"{{{Value(shown, scope)}:d}}\"",
        CallExpression { Callee: MemberExpression { Object: var asked, Property: Identifier { Name: "has" or "includes" } }, Arguments: [var one] } => $"{Value(asked, scope)}.Contains({Value(one, scope)})",
        CallExpression { Callee: MemberExpression { Object: var joined, Property: Identifier { Name: "join" } }, Arguments: [var by] } => $"string.Join({Value(by, scope)}, {Value(joined, scope)})",
        CallExpression { Callee: MemberExpression { Object: var rows, Property: Identifier { Name: "filter" or "map" or "find" } what }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var row }], Body: var says }] } when says is not JsxElementOrFragment =>
            $"{Value(rows, scope)}.{what.Name switch { "filter" => "Where", "map" => "Select", _ => "First" }}({row} => {Value(says, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [row] = row })})",
        MemberExpression { Object: Identifier { Name: var sized }, Property: Identifier { Name: "length" or "size" } } when scope.ContainsKey(sized) && !scope.ContainsKey(sized + ".length") => $"{scope[sized]}.{(kinds.GetValueOrDefault(sized) is { } kept && (kept.StartsWith("List", StringComparison.Ordinal) || kept.StartsWith("HashSet", StringComparison.Ordinal)) ? "Count" : "Length")}",
        // On a phone a menu turns to where there is room by itself.
        ConditionalExpression { Test: Identifier { Name: "isMobile" }, Alternate: var desktop } => Value(desktop, scope),
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: var no } => $"({Truth(test, scope)} ? {Value(yes, scope)} : {Value(no, scope)})",
        _ when Text(node) is { } text => Said(text),
        NumericLiteral or BooleanLiteral => ((Literal)node).Raw,
        Identifier { Name: var name } when scope.TryGetValue(name, out var held) => held,
        MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member } } when scope.TryGetValue(of + "." + member, out var known) => known,
        MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member }, Computed: false } when scope.TryGetValue(of, out var row) => $"{row}.{Pascal(member)}",
        MemberExpression { Object: MemberExpression whole, Property: Identifier { Name: var inner }, Computed: false } => $"{Value(whole, scope)}.{Pascal(inner)}",
        MemberExpression { Object: Identifier { Name: var array }, Property: NumericLiteral { Raw: var at }, Computed: true } when scope.TryGetValue(array, out var several) => $"{several}[{at}]",
        BinaryExpression { Left: var left, Right: var right } sum when Sign(sum) is { } sign => $"{Value(left, scope)} {sign} {Value(right, scope)}",
        NonUpdateUnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral { Raw: var minus } } => "-" + minus,
        CallExpression { Callee: MemberExpression { Object: var whole, Property: Identifier { Name: "slice" } }, Arguments: [NumericLiteral { Raw: "0" }, NumericLiteral { Raw: var few }] } => $"{Value(whole, scope)}.Take({few})",
        TemplateLiteral { Quasis: var words, Expressions: var given } => "$\"" + string.Concat(words.Select((w, i) => w.Value.Cooked!.Replace("\"", "\\\"", StringComparison.Ordinal).Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal) + (i < given.Count ? "{" + Value(given[i], scope) + "}" : ""))) + "\"",
        CallExpression { Callee: MemberExpression { Object: var of, Property: Identifier { Name: "charAt" } }, Arguments: [NumericLiteral { Raw: "0" }] } => $"{Value(of, scope)}[..1]",
        CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var all } when all.All(static a => Text(a) is not null) => Said(string.Join(' ', all.Select(static a => Text(a)))),
        _ => throw new NotSupportedException("holds " + node.Type),
    };

    private static string? Sign(BinaryExpression sum) => sum.Operator switch { Operator.Addition => "+", Operator.Subtraction => "-", Operator.Division => "/", Operator.StrictEquality => "==", Operator.StrictInequality => "!=", Operator.LessThan => "<", Operator.GreaterThan => ">", _ => null };

    // An element, or several without one around them.
    private string Whole(JsxElementOrFragment drawn, int indent, Dictionary<string, string> scope) => drawn switch
    {
        JsxFragment { Children: var several } when several.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space)).ToList() is [JsxElement only] => Markup(only, indent, scope),
        JsxFragment { Children: var several } => "(Component)(" + Inside(several, "(Component)(", indent, scope) + ")",
        _ => Markup((JsxElement)drawn, indent, scope),
    };

    private string Markup(JsxElement element, int indent, Dictionary<string, string>? names = null, IEnumerable<JsxNode>? more = null, NodeList<JsxNode>? inside = null)
    {
        var scope = names ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var name = Name(element);
        var attributes = element.OpeningElement.Attributes.Concat(more ?? []).ToList();
        var written = inside ?? element.Children;
        if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "items" }) is { Value: JsxExpressionContainer { Expression: Identifier or MemberExpression or CallExpression } offered } items)
        {
            // items={frameworks}, and a list drawn by {(item) => …}: in C# the list is where its rows are drawn.
            scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#items"] = Value(offered.Expression, scope) };
            if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "itemToStringValue" }) is { Value: JsxExpressionContainer { Expression: ArrowFunctionExpression { Body: MemberExpression { Property: Identifier { Name: var shown } } } } } says)
            {
                scope["#text"] = Pascal(shown);
                attributes.Remove(says);
            }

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

            if (tables.Links.Contains(name) && Name(drawn) is "a" or "Link")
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
        else if (tables.Parts.ContainsKey(name) && !tables.Later.Contains(name) && !drawnIcons.Contains(name))
        {
            chain.Append("Ui.").Append(name);
        }
        else if (name == "React.Fragment")
        {
            return "(Component)(" + Inside(written, "(Component)(", indent, scope) + ")"; // its key is React's: a row of these has no element to key
        }
        else if (name.Split('.') is [var holder, var member] && scope.TryGetValue(holder, out var of))
        {
            chain.Append(CultureInfo.InvariantCulture, $"{of}.{Pascal(member)}"); // <item.icon />
        }
        else if (helpers.TryGetValue(name, out var helper))
        {
            return Helper(helper, attributes, scope, indent);
        }
        else if (name.EndsWith("Icon", StringComparison.Ordinal) || Regex.IsMatch(name, "^Icon[A-Z]") || drawnIcons.Contains(name))
        {
            chain.Append("Lucide.").Append(tables.IconName(name));
        }
        else if (char.IsUpper(name[0]) && name is not ("Link" or "Image") && tables.HasIcon(name))
        {
            chain.Append("Lucide.").Append(tables.IconName(name)); // a block of the text imports nothing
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
            chain.Append(name == "form" ? $"Form.Model({Model(element)}).OnSubmit(_ => {{ }})" : Pascal(name));
        }
        else
        {
            throw new NotSupportedException("needs " + name);
        }

        if (name == "ComboboxValue" && written.FirstOrDefault(static c => c is JsxExpressionContainer { Expression: ArrowFunctionExpression }) is JsxExpressionContainer { Expression: ArrowFunctionExpression { Body: JsxElementOrFragment drawnBy } })
        {
            // It draws a chip for each answer by itself; what stands beside them stands beside it.
            var beside = drawnBy.ChildNodes.OfType<JsxElement>().Select(e => Markup(e, indent, scope)).ToList();
            return string.Join(",\n" + new string(' ', indent), beside.Prepend("Ui.ComboboxValue"));
        }

        if (name is "SelectValue" or "ComboboxValue" && scope.TryGetValue("#blank", out var unchosen))
        {
            chain.Append($".Placeholder({Said(unchosen)})");
        }

        Bindings(name, attributes, scope, chain);

        // A row's key first, as Rask reads it; what an assistive or a data attribute says last.
        foreach (var attribute in attributes.OrderBy(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } ? n == "key" ? 0 : n is "value" or "defaultValue" ? 1 : n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal) ? 3 : 2 : 2))
        {
            if (name == "ComboboxItem" && attribute is JsxAttribute { Name: JsxIdentifier { Name: "value" }, Value: JsxExpressionContainer { Expression: Identifier { Name: var row } } }
                && element.Children.Any(c => c is JsxExpressionContainer { Expression: Identifier { Name: var shown } } && shown == row))
            {
                chain.Append(CultureInfo.InvariantCulture, $".Value({scope.GetValueOrDefault(row, row)})"); // written out whole, the row is words: its own value
                continue;
            }

            chain.Append(attribute is JsxAttribute said ? Step(name, said, scope) : throw new NotSupportedException("spreads props"));
        }

        return chain + Inside(written, chain.ToString(), indent, scope);
    }

    private string Inside(IEnumerable<Node> written, string chain, int indent, Dictionary<string, string> scope)
    {
        var children = written.SelectMany(child => child is JsxElement wrapper && tables.Nothing.Contains(Name(wrapper)) ? wrapper.Children.Cast<Node>() : new[] { child }).Select(child => Child(child, indent + 4, scope)).Where(static c => c is not null).ToList();
        if (children.Count == 0)
        {
            return "";
        }

        var flat = string.Join(", ", children);
        var oneLine = children.TrueForAll(static c => !c!.Contains('\n', StringComparison.Ordinal)) && flat.Length + chain.Length + indent < 130 && children.Count <= 3 && !children.Exists(static c => c!.Contains('[', StringComparison.Ordinal));
        var pad = new string(' ', indent + 4);
        return oneLine ? $"[{flat}]" : $"[\n{pad}{string.Join(",\n" + pad, children)}\n{new string(' ', indent)}]";
    }

    private string Step(string element, JsxAttribute attribute, Dictionary<string, string> scope)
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

        if (value is ArrowFunctionExpression or Identifier && Regex.IsMatch(name, "^on[A-Z]"))
        {
            return $".{Pascal(name switch { "onCheckedChange" or "onValueChange" => "onChange", _ => name })}({Handler(value, scope)})";
        }

        if (value is ConditionalExpression { Test: Identifier { Name: "isMobile" }, Alternate: var wide })
        {
            value = wide;
        }

        var text = Text(value) ?? value switch { null => "true", NumericLiteral n => n.Raw, BooleanLiteral b => b.Raw, _ => null };
        var given = value is null ? "true" : Value(value, scope);
        var quoted = text is null ? given : Said(text);
        var isPlain = tables.Plain.Contains(element);
        if (text is null && value is not ConditionalExpression { Test: Identifier { Name: "isMobile" } } && name is "variant" or "size" or "orientation" or "side" or "align" or "type" && value is not null && text is null)
        {
            return Chosen(element, name, given);
        }

        if (value is not null && text is null && IsTruth(value) && (name.StartsWith("data-", StringComparison.Ordinal) || name.StartsWith("aria-", StringComparison.Ordinal)))
        {
            quoted = $"{(given.Contains(' ', StringComparison.Ordinal) ? $"({given})" : given)} ? \"true\" : \"false\"";
        }

        return name switch
        {
            "autoHighlight" when element == "Combobox" => "", // the first row always is
            "mode" or "month" or "defaultMonth" or "onMonthChange" when element == "Calendar" => "", // the member bound says what is picked, and the month is that of what is
            "captionLayout" when text == "dropdown" => ".Dropdown()",
            "showWeekNumber" or "fixedWeeks" => $".{Pascal(name)}()",
            "disabled" when element == "Calendar" => $".Unavailable({given})",
            "numberOfMonths" => $".NumberOfMonths({given})",
            "heading" or "pattern" => $".{Pascal(name)}({quoted})",
            "step" when element is "Input" or "InputGroupInput" => "",
            "defaultOpen" when text is null => $".Open({given})",
            "value" when element is "ComboboxItem" && value is Identifier { Name: var whole } && records.Contains(whole) => $".Value({given}.Value){(scope.TryGetValue("#text", out var called) ? $".Text({given}.{called})" : "")}",
            "anchor" or "ref" when given.Length == 0 => "",
            "showClear" or "showTrigger" or "showRemove" => text == "true" ? $".{Pascal(name)}()" : $".{Pascal(name)}(false)",
            "delay" or "closeDelay" or "spacing" => $".{Pascal(name)}({given})",
            "step" when element == "Slider" => $".Step({given})",
            "pressed" or "defaultPressed" => text == "true" ? ".Pressed()" : text == "false" ? ".Pressed(false)" : $".Pressed({given})",
            "alignItemWithTrigger" => text == "true" ? "" : $".AlignItemWithTrigger({given})",
            "key" => $".Key({given})",
            "className" => $".Class({quoted})",
            "variant" or "size" or "orientation" when tables.Parts.GetValueOrDefault(element)?.Choices().FirstOrDefault(a => a.Name == name)?.Default == text => "",
            "variant" or "size" or "orientation" when tables.Parts.GetValueOrDefault(element)?.Defaults.GetValueOrDefault(name) == text => "",
            "variant" or "size" or "orientation" => "." + Pascal(text!),
            "align" when tables.Parts.GetValueOrDefault(element)?.Choices().FirstOrDefault(static a => a.Name == "align") is { } axis => axis.Default == text ? "" : "." + Pascal(text!),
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
            "rel" when tables.Links.Contains(element) => "", // a link to a new window says it by itself
            "width" or "height" or "colSpan" or "ratio" or "min" or "max" or "maxLength" => $".{Pascal(name)}({(value is BinaryExpression { Operator: Operator.Division } ratio ? $"{Value(ratio.Left, scope)} / {Value(ratio.Right, scope)}.0" : given)})",
            "multiple" or "inset" or "isActive" or "showCloseButton" or "checked" or "defaultOpen" when text is "true" or "false" => text == "true" ? $".{(name == "defaultOpen" ? "Open" : Pascal(name))}()" : $".{Pascal(name)}(false)",
            "value" or "defaultValue" => $".Value({(value is NumericLiteral ? given : quoted)})",
            "type" when element is "Button" or "InputGroupButton" => text == "button" ? "" : "." + Pascal(text!),
            "type" when element is "Input" or "InputGroupInput" && tables.InputTypes.TryGetValue(text!, out var type) => $".Type(InputType.{type})",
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

    private string? Child(Node child, int indent, Dictionary<string, string> scope)
    {
        switch (child)
        {
            case JsxText { Value: var raw }:
                // JSX's own rule: a line break and the spaces around it are tables.Nothing.
                var cut = raw.Split('\n');
                var text = string.Join(' ', cut.Select((line, i) => i == 0 && cut.Length == 1 ? line : i == 0 ? line.TrimEnd() : i == cut.Length - 1 ? line.TrimStart() : line.Trim()).Where(static l => l.Length > 0));
                return text.Length == 0 ? null : Said(System.Net.WebUtility.HtmlDecode(text));
            case JsxExpressionContainer { Expression: JsxEmptyExpression }:
                return null;
            // {tree.map((item) => row(item))}
            case JsxExpressionContainer { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: var listed }, Arguments: [ArrowFunctionExpression { Params: [Identifier], Body: CallExpression { Callee: Identifier { Name: var drawing } } }] } } when scope.TryGetValue(drawing, out var method):
                return $"{Value(listed, scope)}.Select({method})";
            case JsxExpressionContainer { Expression: ArrowFunctionExpression { Params: var drawnBy, Body: JsxElementOrFragment line } } when scope.TryGetValue("#items", out var lines):
                var one = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [((Identifier)drawnBy[0]).Name] = ((Identifier)drawnBy[0]).Name };
                records.Add(((Identifier)drawnBy[0]).Name);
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
                    records.Add(called);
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
                return $"{Truth(when, scope)} ? {Whole(shown, indent, scope)} : null";
            case JsxExpressionContainer { Expression: ConditionalExpression { Test: var which, Consequent: JsxElement yes, Alternate: JsxElement no } }:
                return $"{Truth(which, scope)} ? {Markup(yes, indent, scope)} : {Markup(no, indent, scope)}";
            case JsxExpressionContainer { Expression: ConditionalExpression { Test: var asks, Consequent: var first, Alternate: var other } } when first is JsxElementOrFragment || other is JsxElementOrFragment:
                return $"{Truth(asks, scope)} ? {Either(first)} : {Either(other)}";
            case JsxExpressionContainer { Expression: var said }:
                var words = Value(said, scope);
                return said is BinaryExpression ? $"$\"{{{words}}}\"" : words;
            case JsxElementOrFragment element:
                return Whole(element, indent, scope);
            default:
                throw new NotSupportedException("holds an expression");
        }

        string Either(Node side) => side is JsxElementOrFragment part ? "(Component)" + Whole(part, indent, scope).Replace("(Component)(", "(", StringComparison.Ordinal) : Value(side, scope);
    }
}
