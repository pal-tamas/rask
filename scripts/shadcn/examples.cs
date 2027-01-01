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
    IReadOnlyDictionary<string, Part> Parts, string[] Nothing, string[] Later, string[] Links, string[] Presses, string[] Plain,
    IReadOnlyDictionary<string, string> InputTypes, Func<string, string> IconName, Func<string, bool> HasIcon, IReadOnlyList<string> Documented);

// What stands in the class of an example, and what a page shows: Render's own expression where there is nothing else.
internal sealed record Example(string Class, string Shown);

// What can't be said in C#, and where it stands in the original.
internal sealed class Unread(string what, int line) : NotSupportedException(what)
{
    public int Line => line;
}

internal sealed class ExampleTranslator(ExampleTables tables, IReadOnlyDictionary<string, string>? beside = null, IReadOnlyDictionary<string, Shape>? shapes_ = null)
{
    // The rows every component of a block takes, by their names here.
    private readonly Dictionary<string, Row> handedRows = (shapes_ ?? new Dictionary<string, Shape>()).Values.SelectMany(static s => s.Rows).ToDictionary(static r => r.Name, StringComparer.Ordinal);

    // What is being read: where it stops is there, or right before it.
    private Node? at;
    private int[] lines = [];

    // recharts' parts, which Rask.Core has under the same names in one group: the group is said here, and nowhere else.
    private const string Charts = "Chart.";
    private static readonly string[] Recharts = ["AreaChart", "Area", "BarChart", "Bar", "LineChart", "Line", "PieChart", "Pie", "RadarChart", "Radar", "RadialBarChart", "RadialBar", "CartesianGrid", "PolarGrid", "XAxis", "YAxis", "PolarAngleAxis", "PolarRadiusAxis", "LabelList", "Cell", "Sector", "Rectangle"];
    private bool labelIsRecharts;

    // Functions the example keeps for a chart to draw a mark with: React.useCallback(({ index, … }) => …, [activeIndex]).
    private readonly Dictionary<string, ArrowFunctionExpression> marks = [];

    // The rest of what a function that draws a mark is handed, `...props`, and what it is called here.
    private readonly Dictionary<string, string> handed = [];

    // What each of recharts' functions is told of, and the members there are; React writes nothing where recharts says nothing.
    private static readonly Dictionary<string, (string Name, string[] Members)> Told = new(StringComparer.Ordinal)
    {
        ["Bar.shape"] = ("bar", ["index", "fill", "x", "y", "width", "height"]),
        ["Pie.shape"] = ("slice", ["index", "fill", "cx", "cy", "innerRadius", "outerRadius", "startAngle", "endAngle"]),
        ["Line.dot"] = ("dot", ["index", "cx", "cy", "value"]),
        ["Pie.label"] = ("label", ["index", "x", "y", "cx", "cy", "textAnchor", "value"]),
        ["Label.content"] = ("label", ["cx", "cy"]),
        ["PolarAngleAxis.tick"] = ("tick", ["index", "x", "y", "textAnchor", "value"]),
        ["ChartTooltipContent.formatter"] = ("item", ["value", "name", "index"]),
    };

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

    // The example's own components that are a method already.
    private readonly HashSet<string> rows = [];

    // Members of the rows that are a yes or a no.
    private readonly HashSet<string> told = new(StringComparer.Ordinal);

    // Names a block of a page's text speaks of and leaves to the reader, and what they are called here.
    private static readonly Dictionary<string, string> Unsaid = new(StringComparer.Ordinal) { ["code"] = "Snippet", ["output"] = "Output" };

    // What not every row of a list has: Row.key.
    private readonly HashSet<string> sometimes = new(StringComparer.Ordinal);

    // Other functions of the file that draw, and what they became.
    private readonly Dictionary<string, FunctionDeclaration> helpers = [];
    private readonly List<string> methods = [];

    // The file's function that has the browser save a text, and the ones that choose a word.
    private string? downloads;
    private readonly Dictionary<string, string> chooses = [];

    // The controls of a form, as properties of its model.
    private readonly List<(string Id, string Property, string Type, string? Preset)> controls = [];
    private readonly List<string> nested = [];
    private string source = "";
    private string? spreads;
    private string passes = "";
    private JsxElement? formed;

    // date-fns's patterns the examples write a day in, and .NET's.
    private static readonly Dictionary<string, string> Days = new(StringComparer.Ordinal) { ["PPP"] = "MMMM d, yyyy", ["LLL dd, y"] = "MMM dd, yyyy" };

    // Lists of objects, by name.
    private readonly HashSet<string> rowsOf = [];

    // What the functions inside the function speak of.
    private readonly HashSet<string> heard = [];

    // The records of the file's own types.
    private readonly HashSet<string> shapes = [];

    // State that starts as what the page handed over, and the field what the reader chose is kept in.
    private readonly Dictionary<string, string> chosen = new(StringComparer.Ordinal);

    // The functions that spell a number out: formatCurrency.
    private readonly HashSet<string> spells = [];

    // A block of a page's text may speak of a name it doesn't declare.
    private bool loose;

    public Example Translate(string original)
    {
        try
        {
            return Translated(original);
        }
        catch (NotSupportedException why) when (why is not Unread)
        {
            throw new Unread(why.Message, at is { Location.Start.Line: var line } && line <= lines.Length ? lines[line - 1] : 1);
        }
    }

    private Example Translated(string original)
    {
        // One that runs on the site links to what is there; a block that is only shown speaks of the reader's own pages.
        original = loose ? original : Regex.Replace(original, @"(?<=\bhref(?:=|: ))""(/[^""]*)""", m => $"\"{Address(m.Groups[1].Value)}\"");
        source = original;
        var program = Parse(original, out lines);
        var functions = program.Body.Select(static n => n switch { ExportDefaultDeclaration e => (Shown: true, Node: (Node)e.Declaration), ExportNamedDeclaration { Declaration: { } d } => (true, d), _ => (false, n) })
            .Where(static f => f.Node is FunctionDeclaration).Select(static f => (f.Shown, Function: (FunctionDeclaration)f.Node)).ToList();
        var function = functions.Where(static f => f.Shown).ToList() is [var only] ? only.Function : throw new NotSupportedException("shows more than one function");
        foreach (var (_, helper) in functions.Where(f => f.Function != function))
        {
            if (helper.Body.Body.LastOrDefault() is ReturnStatement { Argument: JsxElementOrFragment } || (helper.Body.Body is [ReturnStatement { Argument: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" } } } }] && char.IsUpper(helper.Id!.Name[0])))
            {
                helpers[helper.Id!.Name] = helper;
            }
            else if (Regex.IsMatch(original, $@"function {helper.Id!.Name}\((\w+): string, (\w+): string\) \{{\s*const url = URL\.createObjectURL\(new Blob\(\[\1\], \{{ type: ""text/plain"" \}}\)\)"))
            {
                downloads = helper.Id.Name;
            }
            else if (helper is { Params: [Identifier { Name: var of }], Body.Body: var asks } && Regex.IsMatch(original, $@"function {helper.Id.Name}\({of}: string\)") && asks is [.., ReturnStatement { Argument: var last }] && Text(last) is not null
                     && asks.SkipLast(1).All(static a => a is IfStatement { Consequent: BlockStatement { Body: [ReturnStatement { Argument: var said }] }, Alternate: null } && Text(said) is not null))
            {
                // if (line.startsWith("+")) { return "added" } … return "default": which of several words.
                var takes = new Dictionary<string, string>(StringComparer.Ordinal) { [of] = of };
                kinds[of] = "string";
                chooses.Add(helper.Id.Name, $"private static string {Pascal(helper.Id.Name)}(string {of}) =>\n    {string.Concat(asks.SkipLast(1).Cast<IfStatement>().Select(a => $"{Truth(a.Test, takes)} ? {Said(Text(((ReturnStatement)((BlockStatement)a.Consequent).Body[0]).Argument)!)} : "))}{Said(Text(last)!)};");
            }
            else
            {
                throw new NotSupportedException($"has a function of its own, {helper.Id.Name}");
            }
        }

        // ({ className, ...props }): what a page may say of it besides, which no page of these does.
        spreads = function.Params is [ObjectPattern { Properties: var taken }] && taken.Count > 0 && taken[taken.Count - 1] is RestElement { Argument: Identifier { Name: var rest } } && taken.Take(taken.Count - 1).All(static n => Key(n) == "className") ? rest : null;
        // What the component takes: a property for each.
        var own = shapes_?.GetValueOrDefault(function.Id!.Name);
        if (own is { TakesAny: true } && function.Params is [ObjectPattern { Properties: var all_ }] && all_.Count > 0 && all_[all_.Count - 1] is RestElement { Argument: Identifier { Name: var others_ } })
        {
            spreads = others_;
        }

        passes = string.Concat(own?.Passed.Select(static p => $".{Pascal(p.Name)}({Pascal(p.Name)})") ?? []);
        foreach (var prop in own?.Props ?? [])
        {
            fields.Add($"public {(prop.IsOptional ? "" : "required ")}{prop.Type}{(prop.IsOptional ? "?" : "")} {Pascal(prop.Name)} {{ get; set; }}\n");
            kinds[prop.Name] = prop.Type;
        }

        if (GivenClass(function.Id!.Name))
        {
            fields.Add("public string? Class { get; set; }\n");
        }

        told.UnionWith(handedRows.Values.SelectMany(static r => r.Has).Where(static p => p.Type == "bool").Select(static p => p.Name));
        drawnIcons = [.. program.Body.OfType<ImportDeclaration>().Where(static i => (string)i.Source.Value! is "lucide-react" or "@tabler/icons-react").SelectMany(static i => i.Specifiers).Select(static i => i.Local.Name)];
        labelIsRecharts = Regex.IsMatch(original, @"\bLabel\b[^}]*\} from ""recharts""");
        foreach (Match state in Regex.Matches(original, @"const \[(\w+), (\w+)\]\s*=\s*React\.useState"))
        {
            setters[state.Groups[2].Value] = state.Groups[1].Value;
        }

        var before = new List<string>();
        var scope = (own?.Props ?? []).ToDictionary(static p => p.Name, static p => Pascal(p.Name), StringComparer.Ordinal);
        if (GivenClass(function.Id!.Name))
        {
            scope["className"] = "Class";
        }

        foreach (Match pair in loose ? Regex.Matches(original, @"\b(selected|open|checked|value)=\{(\w+)\}\s+on\w+=\{(set\w+)\}") : Enumerable.Empty<Match>())
        {
            if (setters.TryAdd(pair.Groups[3].Value, pair.Groups[2].Value))
            {
                Keep(pair.Groups[2].Value, pair.Groups[1].Value switch { "selected" => "DateOnly?", "value" => "string?", _ => "bool" });
                scope[pair.Groups[2].Value] = states[pair.Groups[2].Value];
            }
        }

        foreach (var made in function.Body.Body.OfType<VariableDeclaration>().SelectMany(static d => d.Declarations).Select(static d => d.Init).OfType<ArrowFunctionExpression>())
        {
            Hear(made);
        }

        // function showToast() { … } inside it: a method.
        var said = function.Body.Body.OfType<FunctionDeclaration>().Where(static f => f.Params.Count == 0).ToList();
        foreach (var named in said)
        {
            Hear(named.Body);
            scope[named.Id!.Name] = Pascal(named.Id.Name);
        }

        foreach (var declared in program.Body.Select(static n => n is ExportNamedDeclaration { Declaration: VariableDeclaration data } ? data : n).Concat(function.Body.Body.SkipLast(1))
                     .Where(static n => n is not (ImportDeclaration or ExportDefaultDeclaration or ExportNamedDeclaration or FunctionDeclaration or Directive)))
        {
            Declare(declared, scope, before);
        }

        foreach (var method in said)
        {
            var does = Statements(method.Body.Body, new Dictionary<string, string>(scope, StringComparer.Ordinal), 4);
            methods.Insert(0, $"private {(does.Contains("await ", StringComparison.Ordinal) ? "async Task" : "void")} {Pascal(method.Id!.Name)}()\n{{\n{does}\n}}");
        }

        // function handleSubmit(event) { event.preventDefault(); const answers = new FormData(event.currentTarget) … }: a form's answers are handed to it.
        foreach (var submits in function.Body.Body.OfType<FunctionDeclaration>().Where(f => f.Params is [Identifier] && original.Contains($"onSubmit={{{f.Id!.Name}}}", StringComparison.Ordinal)))
        {
            var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [((Identifier)submits.Params[0]).Name] = "#event" };
            var does = Statements(submits.Body.Body, inner, 4);
            methods.Insert(0, $"private {(states.Values.Any(state => Regex.IsMatch(does, $@"\b{state}\b(?!:)")) ? "" : "static ")}void {Pascal(submits.Id!.Name)}(FormData answers)\n{{\n{does}\n}}");
            scope[submits.Id.Name] = Pascal(submits.Id.Name);
        }

        methods.AddRange(chooses.Values);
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

        var whole = string.Join("\n\n", new[] { string.Join('\n', fields).TrimEnd('\n'), render }.Concat(methods).Concat(nested).Where(static p => p.Length > 0));
        return new Example(whole, whole);
    }

    // Whether a file of the block says a class of it: <NavSecondary className="mt-auto" />.
    private bool GivenClass(string component) => shapes_?.GetValueOrDefault("." + component) is not null;

    // What a part of `const data = { … }` is, by the part of the block it goes to: <NavMain items={data.navMain} />.
    private string? Goes(string of, string key) => shapes_ is null ? null
        : Regex.Match(source, $@"<(\w+)\b[^>]*?\b(\w+)=\{{{of}\.{key}\}}") is { Success: true } to ? shapes_.GetValueOrDefault(to.Groups[1].Value)?.Props.FirstOrDefault(p => p.Name == to.Groups[2].Value)?.Type : null;

    // A value of the original as one of `type`: rows as `new(…)`, in the order the record has them.
    private string Made(string type, Node value, Dictionary<string, string> scope)
    {
        at = value;
        if (type.EndsWith("[]", StringComparison.Ordinal))
        {
            return value is ArrayExpression { Elements: var all } ? all.Count == 0 ? "[]" : $"[\n    {string.Join(",\n    ", all.Select(each => Indented(Made(type[..^2], each!, scope), 4)))}\n]" : Value(value, scope);
        }

        if (handedRows.TryGetValue(type, out var row) && value is ObjectExpression { Properties: var has })
        {
            var given = has.OfType<Property>().ToDictionary(static p => Key(p), static p => p.Value, StringComparer.Ordinal);
            return $"new({string.Join(", ", row.Has.OrderBy(static p => p.IsOptional).Where(p => given.ContainsKey(p.Name)).Select(p => (p.IsOptional ? Pascal(p.Name) + ": " : "") + Made(p.Type, given[p.Name], scope)))})";
        }

        return value is JsxElement drawn ? Markup(drawn, 0, scope) : Text(value) is { } text ? Said(Picture(text)) : Value(value, scope);
    }

    private void Hear(Node node)
    {
        if (node is Identifier { Name: var name })
        {
            heard.Add(name);
        }

        foreach (var child in node.ChildNodes.Where(static c => c is not null))
        {
            Hear(child);
        }
    }

    // A block of the text: a function, or its body, or only what it returns, over names the text around it speaks of.
    public Example Block(string code)
    {
        loose = true;
        var bare = Regex.Replace(code, @"^import (?:[^;`]*?) from ""[^""]*""\n?|^import ""[^""]*""\n?|^""use client""\n?|^;(?=<)", static m => m.Value.Contains("lucide", StringComparison.Ordinal) ? m.Value : "", RegexOptions.Multiline).Trim();
        if (!Regex.IsMatch(bare, @"^(?:export )?(?:default )?(?:export default )?function ", RegexOptions.Multiline))
        {
            var at = Regex.Match(bare, @"^return \(|^<", RegexOptions.Multiline);
            bare = at.Value == "<" ? $"export function Block() {{\n{bare[..at.Index]}\nreturn (<>{bare[at.Index..]}</>)\n}}" : $"export function Block() {{\n{bare}\n}}";
        }

        return Translate(bare);
    }

    private void Declare(Node declared, Dictionary<string, string> scope, List<string> before)
    {
        at = declared;
        switch (declared)
        {
            case VariableDeclaration { Declarations: [{ Id: ArrayPattern { Elements: [Identifier { Name: var state }, ..] }, Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useState" } }, Arguments: var starts } }] }:
                State(state, starts.Count == 0 ? null : starts[0], scope);
                return;
            // const plugin = React.useRef(Autoplay(…)): said where the carousel is handed it.
            case VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useRef" } }, Arguments: [CallExpression { Callee: Identifier { Name: "Autoplay" } }] } }] }:
                return;

            // React.useEffect(() => { const timer = setTimeout(() => …, 500) … }, []): once, some time after it is drawn.
            case ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useEffect" } }, Arguments: [ArrowFunctionExpression { Body: BlockStatement { Body: [VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: Identifier { Name: "setTimeout" }, Arguments: [ArrowFunctionExpression { Body: Expression late }, NumericLiteral { Raw: var after }] } }] }, ReturnStatement] } }, ArrayExpression { Elements: [] }] } }:
                methods.Add($"protected override async Task OnMount()\n{{\n    await Task.Delay({after});\n{Statements([new NonSpecialExpressionStatement(late)], scope, 4)}\n}}");
                return;
            case VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: Identifier { Name: "useTheme" } } }] }:
                return; // the page knows its theme: Rask.appearance
            case VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: Identifier { Name: "useCopyToClipboard" } } }] }:
                Keep("isCopied", "bool");
                scope["isCopied"] = states["isCopied"];
                return;
            // const isMobile = useIsMobile(): a page of Rask's is drawn for both, and what a screen's width changes is said in its classes. The wide one's here.
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } phone }, Init: CallExpression { Callee: Identifier { Name: "useIsMobile" } } }] }:
                scope[phone] = "false";
                return;
            // On a phone the sidebar and a menu are as they need to be there without being told.
            case VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: Identifier { Name: "useSidebar" } } }] }:
            // if (!row) return null: C# says by its type that there is one.
            case IfStatement { Consequent: BlockStatement { Body: [ReturnStatement { Argument: NullLiteral }] } }:
                return;
            // A text of several lines, or a name for the element that is spoken of.
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } lines }, Init: { } long_ }] } when Text(long_) is { } several && several.Contains('\n', StringComparison.Ordinal):
                before.Add($"const string {lines} = {Said(several)};");
                scope[lines] = lines;
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } made }, Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useId" } } } }] }:
                fields.Add($"private readonly string _{made} = ElementRef.New().Id;");
                scope[made] = "_" + made;
                kinds[made] = "string";
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } mark }, Init: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "React" }, Property: Identifier { Name: "useCallback" } }, Arguments: [ArrowFunctionExpression drawn_, _] } }] }:
                marks[mark] = drawn_;
                return;
            // const total = React.useMemo(() => ({ desktop: …, mobile: … }), []): a number for each word.
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } figures }, Init: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "React" }, Property: Identifier { Name: "useMemo" } }, Arguments: [ArrowFunctionExpression { Body: ObjectExpression { Properties: var each } }, _] } }] }:
                before.Add($"var {figures} = new Dictionary<string, int>\n{{\n{string.Concat(each.OfType<Property>().Select(p => $"    [\"{Key(p)}\"] = {Value(p.Value, scope)},\n"))}}};");
                scope[figures] = figures;
                return;
            // const filteredData = chartData.filter((item) => { … })
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } some }, Init: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var those }, Property: Identifier { Name: "filter" } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var item }], Body: BlockStatement { Body: var asks } }] } }] } when scope.TryGetValue(those, out var allRows):
                kinds[some] = kinds[allRows];
                kinds[item] = kinds[allRows].TrimEnd('[', ']');
                before.Add($"var {some} = {allRows}.Where({item} =>\n{{\n{Statements(asks, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [item] = item }, 4)}\n}});");
                scope[some] = some;
                return;
            // const ACTIVE_INDEX = 2
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } fixed_ }, Init: NumericLiteral { Raw: var number } }] } when fixed_ == fixed_.ToUpperInvariant():
                scope[fixed_] = Pascal(fixed_.ToLowerInvariant().Replace('_', '-'));
                kinds[fixed_] = "int";
                fields.Add($"private const int {scope[fixed_]} = {number};");
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } word }, Init: { } text }] } when Text(text) is not null:
                scope[word] = Value(text, scope);
                kinds[word] = "string";
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } either }, Init: ConditionalExpression { Test: Identifier { Name: "isMobile" }, Alternate: var wide } }] } when Text(wide) is not null:
                scope[either] = Value(wide, scope);
                return;
            // ["31rem", 1]: said where it is asked for.
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } mixed }, Init: ArrayExpression { Elements: var held } made }] } when held.Any(static e => e is NumericLiteral) && held.Any(static e => Text(e) is not null):
                scope[mixed] = Value(made, scope);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } anchor }, Init: CallExpression { Callee: Identifier { Name: "useComboboxAnchor" } } }] }:
                scope[anchor] = ""; // the list hangs from its own box
                return;
            // const items = [{ name: "scope", required: true }]: the questions a questionnaire is told of, always the same or as an answer has it.
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } asked }, Init: ArrayExpression { Elements: var questions } }] } when Regex.IsMatch(source, $@"<Questionnaire\b[^>]*\bitems=\{{{asked}\}}") && !Regex.IsMatch(source, $@"\b{asked}\.map\("):
                fields.Add($"private static readonly Ui.QuestionnaireItemDefinition[] {Pascal(asked)} =\n{Asked(questions, scope)};");
                scope[asked] = Pascal(asked);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } asked }, Init: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "useMemo" } }, Arguments: [ArrowFunctionExpression { Body: ArrayExpression { Elements: var questions } }, _] } }] }:
                fields.Add($"private Ui.QuestionnaireItemDefinition[] {Pascal(asked)} =>\n{Asked(questions, scope)};");
                scope[asked] = Pascal(asked);
                return;
            // const formatCurrency = (amount: number) => amount.toLocaleString(…)
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } spelt }, Init: ArrowFunctionExpression { Params: [Identifier { Name: var figure }], Body: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "toLocaleString" } } } shown } }] }:
                methods.Add($"private static string {Pascal(spelt)}(double {figure}) =>\n    {Value(shown, new Dictionary<string, string>(StringComparer.Ordinal) { [figure] = figure })};");
                spells.Add(spelt);
                return;
            // const fee = 37.46, const total = royalties - fee
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } sum }, Init: (NumericLiteral or BinaryExpression) and var worth }] } when spells.Count > 0 || Regex.IsMatch(source, @"toLocaleString\(""en-US""") && Regex.IsMatch(source, $@"\({sum}\)"):
                fields.Add($"private const double {Pascal(sum)} = {Value(worth, scope)};");
                scope[sum] = Pascal(sum);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: ArrowFunctionExpression made }] }:
                Local(name, made, scope, before);
                return;
            // const chartConfig = { desktop: { label: "Desktop", color: "…" } } satisfies ChartConfig
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } config }, Init: ObjectExpression { Properties: var series } }] } when Regex.IsMatch(source, @"\} satisfies ChartConfig\b") || (loose && config == "chartConfig"):
                fields.Add($"private static readonly Ui.ChartConfig {Pascal(config)} = new()\n{{\n{string.Concat(series.OfType<Property>().Select(p => $"    [\"{Key(p)}\"] = new() {{ {Named((ObjectExpression)p.Value)} }},\n"))}}};");
                scope[config] = Pascal(config);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } rowsIn }, Init: ArrayExpression { Elements: [ObjectExpression, ..] } charted }] } when Regex.IsMatch(source, $@"\bdata=\{{{rowsIn}\}}") || Regex.IsMatch(source, $@"const \w+ = {rowsIn}\.filter\(") || (loose && rowsIn == "chartData"):
                scope[rowsIn] = Record(rowsIn, charted);
                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } name }, Init: ObjectExpression { Properties: var parts } }] } when helpers.Count > 0 || beside is not null:
                foreach (var part in parts)
                {
                    at = part;
                    if (!Regex.IsMatch(source, $@"\b{name}\.{Key(part)}\b"))
                    {
                        continue; // nobody asks for it
                    }

                    var field = Pascal(Key(part)) is var plain && (beside?.ContainsKey(plain) == true || plain is "User") ? plain + (((Property)part).Value is ArrayExpression ? "Items" : "Shown") : plain;
                    if (Goes(name, Key(part)) is { } typed)
                    {
                        fields.Add($"private static {typed} {field} =>\n    {Indented(Made(typed, ((Property)part).Value, scope), 4)};");
                        (scope[$"{name}.{Key(part)}"], kinds[$"{name}.{Key(part)}"], kinds[field]) = (field, typed, typed);
                        continue;
                    }

                    if (Listed(((Property)part).Value, scope) is { } words && words.StartsWith("[\"", StringComparison.Ordinal))
                    {
                        fields.Add($"private static string[] {field} => {words};");
                        (scope[$"{name}.{Key(part)}"], kinds[field]) = (field, "string[]");
                        continue;
                    }

                    scope[$"{name}.{Key(part)}"] = Record(Key(part), ((Property)part).Value);
                }

                return;
            case VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } tree }, Init: ArrayExpression trees }] } when Regex.Match(source, $@"const {tree}: (\w+)\[\] =") is { Success: true } typed && Shape(typed.Groups[1].Value):
                fields.Add($"private static {typed.Groups[1].Value}[] {Pascal(tree)} =>\n{Shaped(trees, 0)};");
                scope[tree] = Pascal(tree);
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

                if (data is ArrayExpression { Elements: [ObjectExpression, ..] })
                {
                    rowsOf.Add(name);
                }

                if (data is ArrayExpression { Elements: [ObjectExpression, ..] } && heard.Contains(name))
                {
                    scope[name] = Record(name, data); // a handler reads it too, so it is the component's
                    return;
                }

                var list = Listed(data, scope) ?? (data is ArrayExpression ? throw new NotSupportedException("has logic") : Value(data, scope));
                kinds[name] = data is CallExpression { Arguments: [ArrowFunctionExpression { Body: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "findIndex" } } } }, _] } ? "int" : kinds.GetValueOrDefault(name, "");
                before.Add((list.StartsWith('[') ? $"{(data is ArrayExpression { Elements: [NumericLiteral, ..] } ? "int" : "string")}[] {name} = {list}" : $"var {name} = {list}") + ";");
                scope[name] = name;
                return;
            default:
                throw new NotSupportedException("has logic");
        }
    }

    // label: "Desktop", icon: TrendingUp, color: "…", theme: { light: "…", dark: "…" }
    private string Named(ObjectExpression series) => string.Join(", ", series.Properties.OfType<Property>().Select(p => (Key(p), p.Value) switch
    {
        ("label" or "color", _) => $"{Pascal(Key(p))} = {Said(Text(p.Value) ?? throw new NotSupportedException("names a series by more than words"))}",
        ("icon", Identifier { Name: var icon }) => $"Icon = Lucide.{tables.IconName(icon)}",
        ("theme", ObjectExpression { Properties: [Property light, Property dark] }) => $"Theme = new({Said(Text(light.Value)!)}, {Said(Text(dark.Value)!)})",
        var (other, _) => throw new NotSupportedException($"says {other} of a series"),
    }));

    private string Asked(NodeList<Expression?> questions, Dictionary<string, string> scope) => "[\n" + string.Concat(questions.Cast<ObjectExpression>().Select(question =>
        "    new(" + string.Join(", ", question.Properties.OfType<Property>().OrderBy(static p => Key(p) switch { "name" => 0, "required" => 1, "disabled" => 2, _ => 3 }).Select(p => (Key(p), p.Value) switch
        {
            ("name", _) => Value(p.Value, scope),
            ("required" or "disabled", _) => $"{Pascal(Key(p))}: {Truth(p.Value, scope)}",
            ("choices", ArrayExpression { Elements: var choices }) => "Choices: [" + string.Join(", ", choices.Cast<ObjectExpression>().Select(c => c.Properties is [Property { Value: var value }] ? $"new({Value(value, scope)})" : throw new NotSupportedException("asks with more than the values of its answers"))) + "]",
            var (other, _) => throw new NotSupportedException($"asks with {other}"),
        })) + "),\n")) + "]";

    // const [open, setOpen] = React.useState(false): what the control binds to.
    private void State(string state, Node? starts, Dictionary<string, string> scope)
    {
        if (Regex.IsMatch(source, $@"\bmonth=\{{{state}\}}"))
        {
            return; // the calendar shows the month of the day that is bound
        }

        var said = Regex.Match(source, $@"\[{state}, \w+\]\s*=\s*React\.useState<((?:[^<>]|<[^<>]*>)*)>\(").Groups[1].Value;
        if (starts is ObjectExpression { Properties: var several } && said.Length == 0)
        {
            foreach (var each in several)
            {
                Keep($"{state}.{Key(each)}", "", ((Property)each).Value);
            }

            return;
        }

        // React.useState(teams[0]), React.useState(defaultVersion): what the page handed over, until the reader has chosen another.
        if (starts is MemberExpression { Object: Identifier { Name: var among }, Computed: true } && shapes_ is not null && kinds.GetValueOrDefault(among) is { } listed_ && scope.ContainsKey(among) || starts is Identifier { Name: var given_ } && shapes_ is not null && scope.ContainsKey(given_))
        {
            var type = starts is Identifier { Name: var whole_ } ? kinds[whole_] : kinds[((Identifier)((MemberExpression)starts).Object).Name][..^2];
            fields.Add($"private {type}? _{state};");
            fields.Add($"private {type} {Pascal(state)} => _{state} ?? {Value(starts, scope)};");
            (scope[state], kinds[state], chosen[state]) = (Pascal(state), type, "_" + state);
            records.Add(state);
            return;
        }

        Keep(state, said, starts);

        void Keep(string key, string typed, Node? begins)
        {
            var type = typed.Contains("DateRange", StringComparison.Ordinal) ? "DateRange?" : typed.Contains("Date", StringComparison.Ordinal) || begins is NewExpression { Callee: Identifier { Name: "Date" } } ? "DateOnly?"
                : typed == "QuestionnaireItemStatus" ? "Ui.QuestionnaireItemStatus" : typed.Contains("Set<string>", StringComparison.Ordinal) ? "HashSet<string>" : typed == "string[]" ? "List<string>"
                : begins switch
                {
                    BooleanLiteral => "bool",
                    NumericLiteral { Raw: var raw } => raw.Contains('.', StringComparison.Ordinal) ? "double" : "int",
                    ArrayExpression { Elements: [NumericLiteral, ..] all } => all.Any(static n => ((NumericLiteral)n!).Raw.Contains('.', StringComparison.Ordinal)) ? "double[]" : "int[]",
                    MemberExpression { Object: MemberExpression { Object: Identifier { Name: var opening }, Computed: true }, Property: Identifier { Name: var member } } when Held(kinds.GetValueOrDefault(scope.GetValueOrDefault(opening, ""))?.TrimEnd('[', ']'), member) is { } held => held,
                    MemberExpression { Object: Identifier { Name: var of }, Computed: true } when kinds.TryGetValue(of, out var rows) => rows.TrimEnd('[', ']'),
                    _ => Text(begins) is not null ? "string" : throw new NotSupportedException("keeps " + (begins?.TypeText ?? "nothing known")),
                };
            var value = type.StartsWith("Ui.", StringComparison.Ordinal) ? Text(begins) is { } first && Pascal(first) != "Unanswered" ? $" = {type}.{Pascal(first)};" : "" : begins is null or BooleanLiteral { Value: false } or Identifier { Name: "undefined" } or NonUpdateUnaryExpression { Operator: Operator.Void } ? "" : $" = {Value(begins, scope)};";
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
            var type = one.Groups[2].Value switch { "boolean" => "bool", "string" => "string", "number" => "int", var own when Shape(own) => own, var own => throw new NotSupportedException($"has a type of its own, {own}") };
            var called = one.Groups[1].Value is "checked" ? "on" : one.Groups[1].Value;
            inner[one.Groups[1].Value] = called;
            kinds[one.Groups[1].Value] = type;
            takes.Add($"{type} {called}");
        }

        scope[name] = inner[name] = Pascal(name);
        if (made.Body is BlockStatement { Body: [IfStatement { Test: var asks, Consequent: BlockStatement { Body: [ReturnStatement { Argument: JsxElement drawn }] }, Alternate: null }, ReturnStatement { Argument: JsxElement other }] })
        {
            methods.Add($"private static Component {Pascal(name)}({string.Join(", ", takes)}) =>\n    {Truth(asks, inner)}\n        ? {Markup(drawn, 8, inner)}\n        : {Markup(other, 8, inner)};");
            return;
        }

        methods.Add($"private void {Pascal(name)}({string.Join(", ", takes)})\n{{\n{Statements(made.Body is BlockStatement { Body: var body } ? body : throw new NotSupportedException("has logic"), inner, 4)}\n}}");
    }

    // type FileTreeItem = { name: string } | { name: string; items: FileTreeItem[] }: a record; what not every kind of it has may be missing.
    private bool Shape(string called)
    {
        if (shapes.Contains(called) || Regex.Match(source, $@"^type {called} = ((?:[^\n{{]|\{{[^}}]*\}})*)", RegexOptions.Multiline) is not { Success: true } declared)
        {
            return shapes.Contains(called);
        }

        var kindsOf = Regex.Matches(declared.Groups[1].Value, @"\{([^}]*)\}").Select(static k => Regex.Matches(k.Groups[1].Value, @"(\w+): (\w+)(\[\])?").ToDictionary(static m => m.Groups[1].Value, static m => m.Groups[2].Value + m.Groups[3].Value, StringComparer.Ordinal)).ToList();
        nested.Add($"private sealed record {called}({string.Join(", ", kindsOf.SelectMany(static k => k).DistinctBy(static m => m.Key).Select(m => kindsOf.TrueForAll(k => k.ContainsKey(m.Key)) ? $"{m.Value} {Pascal(m.Key)}" : $"{m.Value}? {Pascal(m.Key)} = null"))});");
        return shapes.Add(called);
    }

    private static string Shaped(Node value, int indent) => value switch
    {
        ArrayExpression { Elements: var rows } when rows.All(static r => r is ObjectExpression { Properties.Count: 1 }) => "[" + string.Join(", ", rows.Select(r => Shaped(r!, indent))) + "]",
        ArrayExpression { Elements: var rows } => "[\n" + string.Concat(rows.Select(r => $"{new string(' ', indent + 4)}{Shaped(r!, indent + 4)},\n")) + new string(' ', indent) + "]",
        ObjectExpression { Properties: var parts } => "new(" + string.Join(", ", parts.Select(p => Shaped(((Property)p).Value, indent))) + ")",
        _ => Said(Text(value) ?? throw new NotSupportedException("has a row of more than words")),
    };

    private string Statements(IEnumerable<Node> body, Dictionary<string, string> scope, int indent)
    {
        var pad = new string(' ', indent);
        return string.Join('\n', body.Select(one => one switch
        {
            ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "toast" }, Property: Identifier { Name: var says } }, Arguments: var told } } => $"{pad}{Toast(says, told, scope, indent)};",
            // const id = toast.add(…): only its own button speaks of it, to close it, which a toast's button does by itself.
            VariableDeclaration { Declarations: [{ Init: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "toast" }, Property: Identifier { Name: "add" } }, Arguments: var told } }] } => $"{pad}{Toast("add", told, scope, indent)};",
            // sonner's own: toast("…", { description: "…" })
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: "toast" }, Arguments: [var alone] } } => $"{pad}Toast.Show({Value(alone, scope)});",
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: "toast" }, Arguments: [var heading, ObjectExpression { Properties: [Property { Value: var words } about] }] } } when Key(about) == "description" => $"{pad}Toast.Show({Value(words, scope)}).Heading({Value(heading, scope)});",
            ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var e }, Property: Identifier { Name: "preventDefault" } } } } when scope.GetValueOrDefault(e) == "#event" => "", // the page stays where it is
            VariableDeclaration { Declarations: [{ Id: Identifier { Name: var posted }, Init: NewExpression { Callee: Identifier { Name: "FormData" } } }] } => Named(posted),
            // const answers = { task: formData.get("task"), … }: only names for what is read once.
            VariableDeclaration { Declarations: [{ Id: Identifier { Name: var several }, Init: ObjectExpression { Properties: var each } }] } => Named(several, each),
            // if (!selected) return: `First` has found one.
            IfStatement { Test: NonUpdateUnaryExpression { Operator: Operator.LogicalNot, Argument: Identifier }, Consequent: BlockStatement { Body: [ReturnStatement { Argument: null }] }, Alternate: null } => "",
            BlockStatement { Body: var all } => Statements(all, scope, indent),
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var set }, Arguments: [var to] } } when setters.TryGetValue(set, out var state) && scope.TryGetValue(state, out var field) => $"{pad}{chosen.GetValueOrDefault(state, field)} = {Value(to, scope)};",
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var set } } } when setters.TryGetValue(set, out var state) && !scope.ContainsKey(state) => "", // state no control of Rask's needs
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: var saves }, Arguments: [var kept, var called] } } when saves == downloads => $"{pad}Download.File({Value(called, scope)}, Encoding.UTF8.GetBytes({Value(kept, scope)}));",
            ExpressionStatement { Expression: CallExpression { Callee: Identifier { Name: "copyToClipboard" }, Arguments: [var copied] } } => $"{pad}await Navigator.Clipboard.WriteText({Value(copied, scope)});\n{pad}IsCopied = true;",
            ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: "add" or "delete" } does }, Arguments: [var which] } } when scope.ContainsKey(of) =>
                $"{pad}{scope[of]}.{(does.Name == "add" ? "Add" : "Remove")}({Value(which, scope)});",
            // startDate.setDate(startDate.getDate() - days)
            ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var day }, Property: Identifier { Name: "setDate" } }, Arguments: [BinaryExpression { Operator: Operator.Subtraction, Left: CallExpression { Callee: MemberExpression { Object: Identifier { Name: var from }, Property: Identifier { Name: "getDate" } } }, Right: var days }] } } when day == from && kinds.GetValueOrDefault(day) == "DateOnly" => $"{pad}{day} = {day}.AddDays(-{Value(days, scope)});",
            ExpressionStatement { Expression: AssignmentExpression { Operator: Operator.Assignment, Left: Identifier { Name: var given }, Right: var becomes } } when scope.GetValueOrDefault(given) == given => $"{pad}{given} = {Value(becomes, scope)};",
            ReturnStatement { Argument: { } answer } => $"{pad}return {Value(answer, scope)};",
            VariableDeclaration { Declarations: [{ Id: Identifier { Name: var name }, Init: { } init }] } => Local(name, init),
            IfStatement { Test: var test, Consequent: var then, Alternate: var otherwise } =>
                $"{pad}if ({Truth(test, scope)})\n{pad}{{\n{Statements([then], scope, indent + 4)}\n{pad}}}" + (otherwise is null ? "" : otherwise is IfStatement ? $"\n{pad}else {Statements([otherwise], scope, indent).TrimStart()}" : $"\n{pad}else\n{pad}{{\n{Statements([otherwise], scope, indent + 4)}\n{pad}}}"),
            _ => throw new NotSupportedException("has logic"),
        }).Where(static line => line.Length > 0));

        string Named(string name, IEnumerable<Node>? each = null)
        {
            scope[name] = "answers";
            foreach (var part in each?.OfType<Property>() ?? [])
            {
                scope[$"{name}.{Key(part)}"] = Value(part.Value, scope);
                kinds[$"{name}.{Key(part)}"] = part.Value is Identifier { Name: var state } ? kinds.GetValueOrDefault(state, "") : "";
            }

            return "";
        }

        string Local(string name, Node init)
        {
            if (Posted(init, scope) is { } posted)
            {
                scope["#" + name] = posted; // said where it is read
                return "";
            }

            var value = Value(init, scope);
            scope[name] = name;
            kinds[name] = init is NewExpression { Callee: Identifier { Name: "Date" } } ? "DateOnly" : init is NumericLiteral ? "int" : kinds.GetValueOrDefault(name, "");
            return init is NewExpression { Callee: Identifier { Name: "Set" } } ? $"{pad}HashSet<string> {name} = {value};" : $"{pad}var {name} = {value};";
        }
    }

    // toast.add({ type: "success", title: "…", description: "…", actionProps: { children: "Undo", onClick() { … } } }), toast.promise(new Promise(…), { … })
    private string Toast(string says, IReadOnlyList<Expression> told, Dictionary<string, string> scope, int indent)
    {
        if (says is "add" && told is [ObjectExpression { Properties: var parts }])
        {
            Node? Of(string name) => parts.FirstOrDefault(p => Key(p) == name) is Property { Value: var value } ? value : null;
            if (parts.FirstOrDefault(static p => Key(p) is not ("type" or "title" or "description" or "actionProps" or "priority")) is { } other)
            {
                throw new NotSupportedException($"says {Key(other)} of a toast");
            }

            var (title, words) = (Of("title"), Of("description"));
            var said = $"Toast.{(Of("type") is { } type ? Pascal(Text(type)!) : "Show")}({Value((words ?? title)!, scope)})" + (words is null || title is null ? "" : $".Heading({Value(title, scope)})");
            if (Of("actionProps") is not ObjectExpression { Properties: var button })
            {
                return said;
            }

            var pressed = button.OfType<Property>().FirstOrDefault(static p => Key(p) == "onClick")?.Value is FunctionExpression { Body.Body: var does } ? Statements(does.Where(static d => !Closes(d)), scope, indent + 4) : throw new NotSupportedException("has a button on a toast that does nothing");
            return $"{said}.Action({Value(((Property)button.First(static p => Key(p) == "children")).Value, scope)}, () => {(pressed.Length == 0 ? "{ }" : "{ " + pressed.Trim() + " }")})";
        }

        if (says is "promise" && told is [NewExpression { Callee: Identifier { Name: "Promise" }, Arguments: [ArrowFunctionExpression { Body: BlockStatement { Body: [ExpressionStatement { Expression: CallExpression { Arguments: [ArrowFunctionExpression { Body: CallExpression { Arguments: [ObjectExpression { Properties: [Property made] }] } }, NumericLiteral { Value: var after }] } }] } }] },
            ObjectExpression { Properties: [Property { Value: var loading }, Property { Value: ArrowFunctionExpression { Params: [Identifier { Name: var given }], Body: var success } }, Property { Value: var error }] }])
        {
            // The work the page pretends to do: what it makes, some time later.
            var shape = Regex.Match(source, @"new Promise<\{ (\w+): (\w+) \}>") is { Success: true, Groups: var g } && g[2].Value == "string" ? Pascal(g[1].Value) : throw new NotSupportedException("waits for something that isn't known");
            nested.Add($"private sealed record {Pascal(given)}(string {shape});");
            methods.Add($"private static async Task<{Pascal(given)}> Create()\n{{\n    await Task.Delay({after});\n    return new({Value(made.Value, scope)});\n}}");
            var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [given] = given };
            return $"await Toast.Promise(Create(), {Value(loading, scope)}, {given} => {Value(success, inner)}, {Value(error, scope)})";
        }

        if (says is "success" or "info" or "warning" or "error" && told is [var alone])
        {
            return $"Toast.{Pascal(says)}({Value(alone, scope)})";
        }

        throw new NotSupportedException($"calls toast.{says} in a way that isn't known");

        static bool Closes(Node node) => node is ExpressionStatement { Expression: CallExpression { Callee: MemberExpression { Object: Identifier { Name: "toast" }, Property: Identifier { Name: "close" } } } };
    }

    // onClick={() => setOpen(true)}, onCheckedChange={(checked) => row(id, checked === true)}, onCheckedChange={all}
    private string Handler(Node? handler, Dictionary<string, string> scope)
    {
        if (handler is Identifier { Name: var sets } && setters.TryGetValue(sets, out var set) && scope.TryGetValue(set, out var into))
        {
            return $"{set} => {{ {into} = {set}; }}";
        }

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
        takes = body.Contains("await ", StringComparison.Ordinal) ? "async " + takes : takes;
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
            chain.Append(CultureInfo.InvariantCulture, $".Open({field}).OnOpenChange(open => {{ {field} = open; }})");
            return;
        }

        chain.Append(CultureInfo.InvariantCulture, $".Bind(() => {field})");
        if (name is "InputOTP" || kinds.GetValueOrDefault(state) is "int" or "double" or "int[]" or "double[]")
        {
            chain.Append(".Live()"); // as it moves or is typed, which is when shadcn's page hears of it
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
        if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "id" }) is null && name is "Input" or "SidebarInput" && attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "placeholder" }) is { Value: var hint } && controls.FirstOrDefault(c => c.Id == "#" + Text(hint)) is { Property: { } named })
        {
            chain.Append(CultureInfo.InvariantCulture, $".Bind(() => _answers.{named})");
            return;
        }

        if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "id" }) is not { } id || controls.FirstOrDefault(c => c.Id == Text(id.Value) && name is "Input" or "SidebarInput" or "Textarea" or "Checkbox" or "Switch") is not { Property: { } property })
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
            if (id is null || inside.FirstOrDefault(e => Text(Attribute(e, "id")) == id) is not { } control || Name(control) is not ("Input" or "SidebarInput" or "Textarea" or "Checkbox" or "Switch"))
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

        // With no label and no id, the words inside it say what it asks for: <SidebarInput type="email" placeholder="Email" />.
        foreach (var hinted in inside.Where(static e => Name(e) is "Input" or "SidebarInput" && Attribute(e, "id") is null && Text(Attribute(e, "placeholder")) is { } hint && Regex.IsMatch(hint, @"\A\w+\z")))
        {
            var hint = Text(Attribute(hinted, "placeholder"))!;
            controls.Add(("#" + hint, Pascal(hint), "string?", null));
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
    // function ListItem({ title, children, href, ...props }): a method that takes them. Only a key comes in by `props`, and it is said of what the method draws.
    private string? Rows(FunctionDeclaration helper, List<JsxNode> given, NodeList<JsxNode> written, Dictionary<string, string> scope, int indent)
    {
        if (helper.Params is not [ObjectPattern { Properties: var takes }] || !takes.Any(static t => t is RestElement) || takes.OfType<Property>().Select(static p => Key(p)).Where(static k => k is not ("className" or "children")).ToList() is not { Count: > 0 } props)
        {
            return null;
        }

        var name = helper.Id!.Name;
        if (rows.Add(name))
        {
            var outer = spreads;
            spreads = "props";
            var inner = props.ToDictionary(static p => p, static p => p, StringComparer.Ordinal);
            inner["children"] = "children";
            var drawn = Markup((JsxElement)((ReturnStatement)helper.Body.Body.Single()).Argument!, 0, inner);
            methods.Add($"private static Component {name}({string.Concat(props.Select(static p => $"string {p}, "))}Component? children) =>\n    {Indented(drawn, 4)};");
            spreads = outer;
        }

        string Said(string prop) => Value(given.OfType<JsxAttribute>().First(a => ((JsxIdentifier)a.Name).Name == prop) is { Value: var value } ? value is JsxExpressionContainer { Expression: var e } ? e : value! : throw new NotSupportedException($"gives no {prop}"), scope);
        var key = given.OfType<JsxAttribute>().Any(static a => a.Name is JsxIdentifier { Name: "key" }) ? $".Key({Said("key")})" : "";
        var inside = written.Select(c => Child(c, indent + 4, scope)).OfType<string>().ToList() is [var only] ? only : throw new NotSupportedException($"holds several in {name}");
        return $"{name}({string.Join(", ", props.Select(Said).Append(inside))}){key}";
    }

    // function SidebarSection({ label, children, className }: { label: string, … }): a method that takes its words, and what stands in it.
    private string? Framed(FunctionDeclaration helper, List<JsxNode> given, NodeList<JsxNode> written, Dictionary<string, string> scope, int indent)
    {
        if (helper.Params is not [ObjectPattern { Properties: var takes }] || takes.Any(static t => t is RestElement) || !takes.Any(static t => Key(t) == "children") || helper.Body.Body is not [ReturnStatement { Argument: JsxElement drawn }])
        {
            return null;
        }

        var name = helper.Id!.Name;
        var props = takes.Select(static t => Key(t)).Where(static k => k != "children").ToList();
        if (rows.Add(name))
        {
            var inner = props.Append("children").ToDictionary(static p => p, static p => p, StringComparer.Ordinal);
            methods.Add($"private static Component {name}({string.Concat(props.Select(static p => $"string {p}, "))}params Component[] children) =>\n    {Indented(Markup(drawn, 0, inner), 4)};");
        }

        var said = given.OfType<JsxAttribute>().ToDictionary(static a => ((JsxIdentifier)a.Name).Name, a => Value(a.Value is JsxExpressionContainer { Expression: var e } ? e : a.Value!, scope), StringComparer.Ordinal);
        var pad = new string(' ', indent + 4);
        return $"{name}({string.Join(", ", props.Select(p => said.GetValueOrDefault(p, "\"\"")))},\n{pad}{string.Join($",\n{pad}", written.Select(c => Child(c, indent + 4, scope)).OfType<string>())})";
    }

    // function DiffLines({ diff }: { diff: string }), given what a row of a list holds: a method that takes it.
    private string? Typed(FunctionDeclaration helper, List<JsxNode> given, Dictionary<string, string> scope)
    {
        var name = helper.Id!.Name;
        var takes = Regex.Matches(Regex.Match(source, $@"function {name}\(\{{[^}}]*\}}: \{{([^}}]*)\}}\)").Groups[1].Value, @"(\w+): (\w+)").Select(static m => (Name: m.Groups[1].Value, Type: m.Groups[2].Value switch { "string" => "string", "number" => "int", "boolean" => "bool", _ => "" })).ToList();
        var said = given.OfType<JsxAttribute>().ToDictionary(static a => ((JsxIdentifier)a.Name).Name, a => Value(a.Value is JsxExpressionContainer { Expression: var e } ? e : a.Value!, scope), StringComparer.Ordinal);
        if (takes.Count == 0 || takes.Exists(t => t.Type.Length == 0 || !said.ContainsKey(t.Name)) || !said.Values.Any(value => records.Any(row => value.StartsWith(row + ".", StringComparison.Ordinal))))
        {
            return null;
        }

        if (rows.Add(name))
        {
            var inner = takes.ToDictionary(static t => t.Name, static t => t.Name, StringComparer.Ordinal);
            foreach (var (prop, type) in takes)
            {
                kinds[prop] = type;
            }

            var before = new List<string>();
            foreach (var declared in helper.Body.Body.SkipLast(1))
            {
                Declare(declared, inner, before);
            }

            var last = ((ReturnStatement)helper.Body.Body[^1]).Argument!;
            var drawn = last is JsxElementOrFragment one ? Whole(one, 0, inner) : Child(new JsxExpressionContainer(last), 0, inner)!;
            var head = $"private static {(last is JsxElementOrFragment ? "Component" : "IEnumerable<Component?>")} {name}({string.Join(", ", takes.Select(static t => $"{t.Type} {t.Name}"))})";
            methods.Add(before.Count == 0 ? $"{head} =>\n    {Indented(drawn, 4)};" : $"{head}\n{{\n    {Indented(string.Join('\n', before), 4)}\n\n    return {Indented(drawn, 4)};\n}}");
        }

        return $"{name}({string.Join(", ", takes.Select(t => said[t.Name]))}){(said.TryGetValue("key", out var key) ? $".Key({key})" : "")}";
    }

    private string Helper(FunctionDeclaration helper, List<JsxNode> given, Dictionary<string, string> scope, int indent)
    {
        var name = helper.Id!.Name;
        if (helper.Params is [ObjectPattern { Properties: var takes }] && takes.FirstOrDefault(static t => t is RestElement) is RestElement { Argument: Identifier { Name: var others } })
        {
            // function Spinner({ className, ...props }): one element, which takes what the call site gives it.
            var one = helper.Body.Body is [ReturnStatement { Argument: JsxElement only }] ? only : throw new NotSupportedException($"has a component of its own that takes any prop, {name}");
            var outer = spreads;
            spreads = others;
            methods.Add($"private Component {name}() =>\n    {Indented(Markup(one, 0, new Dictionary<string, string>(StringComparer.Ordinal), given), 4)};");
            spreads = outer;
            return name + "()";
        }

        if (helper.Params is not [ObjectPattern])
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
        if (value is not (ObjectExpression or ArrayExpression) || value is ArrayExpression { Elements: var held } && !held.All(static e => e is ObjectExpression))
        {
            throw new NotSupportedException("keeps data that is no list of rows");
        }

        var rows = value is ArrayExpression { Elements: var all } ? all.Cast<ObjectExpression>().ToList() : [(ObjectExpression)value];
        var field = helpers.ContainsKey(Pascal(name)) ? Pascal(name) + "Items" : Pascal(name); // a part of the example has the name already
        var type = Shape(field.EndsWith('s') && !setters.Values.Any(state => Pascal(state) == field[..^1]) ? field[..^1] : value is ArrayExpression ? (field == "ChartData" ? "Chart" : field.TrimEnd('s')) + "Row" : field, rows);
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
            sometimes.UnionWith(keys.Where(key => !from.TrueForAll(r => r.Properties.Any(p => Key(p) == key))).Select(key => $"{called}.{key}"));
            var takes = keys.Select(key =>
            {
                var held = from.SelectMany(r => r.Properties).Where(p => Key(p) == key).Select(static p => ((Property)p).Value).ToList();
                return held[0] switch
                {
                    ArrayExpression => $"{Shape(called + "Item", [.. held.SelectMany(static h => ((ArrayExpression)h).Elements).Cast<ObjectExpression>()])}[] {Pascal(key)}",
                    Identifier => $"LucideIcon {Pascal(key)}",
                    JsxElement => $"Component {Pascal(key)}",
                    BooleanLiteral => $"bool {Pascal(key)} = false",
                    NumericLiteral when held.Count == from.Count => $"{(held.Exists(static h => h is NumericLiteral { Raw: var raw } && raw.Contains('.', StringComparison.Ordinal)) ? "double" : "int")} {Pascal(key)}",
                    _ when held.Count == from.Count && held.TrueForAll(static h => Day(h) is not null) => $"DateOnly {Pascal(key)}",
                    _ when held.Count < from.Count => $"string? {Pascal(key)} = null",
                    _ => $"string {Pascal(key)}",
                };
            }).ToList();
            nested.Add($"private sealed record {called}({string.Join(", ", takes.OrderBy(static t => t.EndsWith("= false", StringComparison.Ordinal) ? 2 : t.EndsWith("= null", StringComparison.Ordinal) ? 1 : 0))});");
            return called;
        }

        string New(string of, ObjectExpression row) => $"new {of}({string.Join(", ", row.Properties.OrderBy(static p => ((Property)p).Value is BooleanLiteral).Select(p => ((Property)p).Value switch
        {
            ArrayExpression { Elements: var inner } => "[" + string.Join(", ", inner.Select(i => New(of + "Item", (ObjectExpression)i!) is var n ? "new" + n[n.IndexOf('(', StringComparison.Ordinal)..] : "")) + "]",
            BooleanLiteral { Raw: var on } => $"{Pascal(Key(p))}: {on}",
            JsxElement drawn => Markup(drawn, 0),
            var day when Day(day) is { } on => $"new({on.Year}, {on.Month}, {on.Day})",
            var words when Text(words) is { } text => (sometimes.Contains($"{of}.{Key(p)}") ? Pascal(Key(p)) + ": " : "") + Said(Picture(text)),
            var plain => Value(plain, new Dictionary<string, string>(StringComparer.Ordinal)),
        }))})";
    }

    // "2024-04-01": a day.
    private static DateOnly? Day(Node node) => Text(node) is { Length: 10 } said && DateOnly.TryParseExact(said, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    // What a member of the rows a chart draws is, by its name in the original: "string", "int", "DateOnly".
    private string? Held(string? row, string member) => row is null ? null : handedRows.GetValueOrDefault(row)?.Has.FirstOrDefault(p => p.Name == member)?.Type ?? nested.Select(n => Regex.Match(n, $@"record {row}\(.*?(\w+\??) {Pascal(member)}\b")).FirstOrDefault(static m => m.Success)?.Groups[1].Value;

    // The members of a row that are numbers.
    private string[] Figures(string? row) => row is null ? [] : [.. nested.Where(n => n.Contains($"record {row}(", StringComparison.Ordinal)).SelectMany(static n => Regex.Matches(n, @"\b(?:int|double) (\w+)")).Select(static m => m.Groups[1].Value)];

    // Whether a value is yes or no, as far as the example says.
    private bool IsTruth(Node node) => node switch
    {
        BooleanLiteral or NonUpdateUnaryExpression { Operator: Operator.LogicalNot } => true,
        BinaryExpression sum => sum is LogicalExpression || Sign(sum) is "==" or "!=" or "<" or ">" or "<=" or ">=",
        CallExpression { Callee: MemberExpression { Property: Identifier { Name: "has" or "includes" or "startsWith" } } } => true,
        Identifier { Name: var name } => kinds.GetValueOrDefault(name) is "bool" || !kinds.ContainsKey(name),
        MemberExpression { Object: Identifier { Name: var row }, Property: Identifier { Name: var member }, Computed: false } => records.Contains(row) && told.Contains(member),
        _ => false,
    };

    // A question as C# asks it: one of a value that may be missing asks whether it is there.
    private string Truth(Node node, Dictionary<string, string> scope) =>
        node is ChainExpression { Expression: MemberExpression { Object: Identifier { Name: var range }, Property: Identifier { Name: "from" } } } && kinds.GetValueOrDefault(range) == "DateRange?" ? $"{scope[range]} is not null"
        : node is BinaryExpression { Operator: Operator.In, Left: var member, Right: var of } ? $"{Value(of, scope)}.{Pascal(Text(member)!)} is not null"
        : (node is ChainExpression { Expression: var chained } ? chained : node) is MemberExpression { Property: Identifier { Name: "length" }, Object: var counted } ? $"{Value(counted, scope)} is {{ Length: > 0 }}"
        : IsTruth(node) ? Value(node, scope) : $"{Value(node, scope)} is not null";

    // { label: "Select a fruit", value: null }: the words, else null.
    private static string? Blank(Node? row) => row is ObjectExpression { Properties: var said } && said.Any(static p => Key(p) == "value" && ((Property)p).Value is NullLiteral) ? Text(((Property)said.First(static p => Key(p) == "label")).Value) : null;

    // [ "a", "b" ], [ { label: "A", value: "a" } ] and Array.from({ length: 50 }).map((_, i, a) => …)
    private string? Listed(Node data, Dictionary<string, string>? known = null)
    {
        var names = known ?? new Dictionary<string, string>(StringComparer.Ordinal);
        switch (data)
        {
            case ArrayExpression { Elements: var counts } when counts.All(static e => e is NumericLiteral):
                return "[" + string.Join(", ", counts.Select(static e => ((NumericLiteral)e!).Raw)) + "]";
            case ArrayExpression { Elements: var all } when all.All(static e => Text(e) is not null):
                return "[" + string.Join(", ", all.Select(static e => Said(Text(e)!))) + "]";
            case ArrayExpression { Elements: var all } when all.All(static e => e is ObjectExpression):
                var rows = all.Where(static e => Blank(e) is null).Select(static e => ((ObjectExpression)e!).Properties.ToDictionary(static p => Key(p), static p => ((Property)p).Value, StringComparer.Ordinal)).ToList();
                told.UnionWith(rows.SelectMany(static r => r).Where(static m => m.Value is BooleanLiteral).Select(static m => m.Key));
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
            JsxElement icon when shapes_ is not null => Markup(icon, 0, names),
            _ => Text(value) is { } text ? Said(Picture(text)) : throw new NotSupportedException("has a list of more than words"),
        };
    }

    // A page of shadcn's own site: ours of the same thing.
    private string Address(string page) => page switch
    {
        "/" or "/docs" => page,
        "/components" or "/docs/components" => "/ui/components",
        "/docs/installation" => "/docs/guides/installation",
        _ when Regex.Match(page, @"\A/docs/(?:primitives|components)/(?:base/|radix/)?([\w-]+)\z") is { Success: true } of && tables.Documented.Contains(of.Groups[1].Value) => "/ui/components/" + of.Groups[1].Value,
        _ => throw new NotSupportedException($"links to {page} of shadcn's site, and no page here is about it"),
    };

    // A picture from another address isn't copied and isn't asked for: ours stands in.
    private static string Picture(string address) => Regex.Match(address, @"\Ahttps://(github\.com/[\w-]+\.png|images\.unsplash\.com|avatar\.vercel\.sh)|\A/avatars/|\A/placeholder\.svg") is { Success: true } from ? from.Value.Contains("unsplash", StringComparison.Ordinal) || from.Value.Contains("placeholder", StringComparison.Ordinal) ? "/img/picture.svg" : "/img/person.svg" : address;

    // A value of an example: words, a number, a name the list gives, and words with either in them.
    private string Value(Node node, Dictionary<string, string> scope) => node switch
    {
        // React.useMemo(() => chartData.reduce((acc, curr) => acc + curr.visitors, 0), []): worked out as it is drawn.
        CallExpression { Callee: MemberExpression { Object: Identifier { Name: "React" }, Property: Identifier { Name: "useMemo" } }, Arguments: [ArrowFunctionExpression { Params: [], Body: var once }, _] } => Value(once is BlockStatement { Body: [ReturnStatement { Argument: { } made }] } ? made : once, scope),
        CallExpression { Callee: MemberExpression { Object: var added, Property: Identifier { Name: "reduce" } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var sum }, Identifier { Name: var each }], Body: BinaryExpression { Operator: Operator.Addition, Left: Identifier { Name: var before }, Right: var more } }, NumericLiteral { Raw: "0" }] } when sum == before =>
            $"{Value(added, scope)}.Sum(row => {Value(more, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [each] = "row" })})",
        // Math.max(...rows.map((row) => row.amount))
        CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Math" }, Property: Identifier { Name: "max" or "min" } most }, Arguments: [SpreadElement { Argument: var among }] } => $"{Value(among, scope)}.{Pascal(most.Name)}()",
        // (item.amount / most) * 100: of two whole numbers, in hundredths, which C# would have cut to nothing.
        BinaryExpression { Operator: Operator.Multiplication, Left: BinaryExpression { Operator: Operator.Division, Left: var share, Right: var whole_ }, Right: NumericLiteral { Raw: "100" } } => $"100 * {Value(share, scope)} / {Value(whole_, scope)}",
        // amount.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 })
        CallExpression { Callee: MemberExpression { Object: var money, Property: Identifier { Name: "toLocaleString" } }, Arguments: [_, ObjectExpression { Properties: var digits }] } when digits.All(static d => Key(d) is "minimumFractionDigits" or "maximumFractionDigits") && digits.Select(static d => ((Property)d).Value).OfType<NumericLiteral>().Select(static d => d.Raw).Distinct().ToList() is [var decimals] =>
            $"{Value(money, scope)}.ToString(\"N{decimals}\", CultureInfo.InvariantCulture)",
        CallExpression { Callee: Identifier { Name: var says_ }, Arguments: [var told_] } when spells.Contains(says_) => $"{Pascal(says_)}({Value(told_, scope)})",
        CallExpression { Callee: MemberExpression { Object: var figured, Property: Identifier { Name: "toLocaleString" } }, Arguments: [] } => Value(figured, scope) is var figures && figured is BinaryExpression ? $"$\"{{({figures}):N0}}\"" : $"$\"{{{figures}:N0}}\"",
        // (viewBox.cy || 0) + 24: here there is always one.
        LogicalExpression { Operator: Operator.LogicalOr, Left: MemberExpression sure, Right: NumericLiteral { Raw: "0" } } => Value(sure, scope),
        // typeof y === "number" ? y : 0
        ConditionalExpression { Test: BinaryExpression { Left: NonUpdateUnaryExpression { Operator: Operator.TypeOf } }, Consequent: var typed } => Value(typed, scope),
        // chartConfig[name]?.label || name
        LogicalExpression { Operator: Operator.LogicalOr, Left: ChainExpression { Expression: MemberExpression { Object: MemberExpression { Object: Identifier { Name: "chartConfig" }, Computed: true }, Property: Identifier { Name: "label" } } } named, Right: Identifier other } => $"{Value(named, scope).TrimEnd('!')} ?? {Value(other, scope)}",
        MemberExpression { Object: MemberExpression { Object: Identifier { Name: "chartConfig" }, Property: MemberExpression or ChainExpression, Computed: true } asked, Property: Identifier { Name: "label" }, Computed: false } => $"ChartConfig[{Value(asked.Property, scope)}].Label!",
        CallExpression { Callee: MemberExpression { Object: var searched, Property: Identifier { Name: "findIndex" } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var tried }], Body: var fits }] } => $"Array.FindIndex({Value(searched, scope)}, {tried} => {Value(fits, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [tried] = tried })})",
        // total[key]
        MemberExpression { Object: Identifier { Name: var counted }, Property: Identifier { Name: var word }, Computed: true } when scope.GetValueOrDefault(counted) == counted && scope.TryGetValue(word, out var its) => $"{counted}[{its}]",
        MemberExpression { Object: Identifier { Name: "chartConfig" }, Property: Identifier { Name: var series }, Computed: true } when scope.TryGetValue(series, out var its) => $"ChartConfig[{its}]",
        MemberExpression { Object: Identifier { Name: var listOf }, Property: Identifier { Name: var nth }, Computed: true } when kinds.GetValueOrDefault(nth) == "int" && scope.TryGetValue(listOf, out var rowsHeld) && scope.TryGetValue(nth, out var at_) => $"{rowsHeld}[{at_}]",
        ChainExpression { Expression: var reached } => Value(reached, scope),
        // What a form posted: formData.get("task") ?? "None", formData.getAll("checks").join(", ") || "None"
        BinaryExpression { Operator: Operator.NullishCoalescing or Operator.LogicalOr, Left: var there, Right: var otherwise } when Posted(there, scope) is { } posted =>
            posted.StartsWith("answers.GetAll", StringComparison.Ordinal) ? $"string.Join(\", \", {posted}.DefaultIfEmpty({Value(otherwise, scope)}))" : $"answers.GetValueOrDefault({posted["answers.Get(".Length..^1]}, {Value(otherwise, scope)})",
        _ when Posted(node, scope) is { } posted => posted,
        // status === "skipped"
        BinaryExpression { Left: MemberExpression { Object: Identifier { Name: var its }, Property: Identifier { Name: var state } }, Right: var word } asks when kinds.GetValueOrDefault($"{its}.{state}") is { } type && type.StartsWith("Ui.", StringComparison.Ordinal) && Text(word) is { } called && Sign(asks) is { } how => $"{scope[$"{its}.{state}"]} {how} {type}.{Pascal(called)}",
        NonUpdateUnaryExpression { Operator: Operator.Void } => "null", // esbuild's undefined
        NonUpdateUnaryExpression { Operator: Operator.LogicalNot, Argument: var not } => IsTruth(not) ? "!" + Value(not, scope) : $"{Value(not, scope)} is null",
        Identifier { Name: "undefined" } or NullLiteral => "null",
        Identifier { Name: "children" } when loose => "Children ?? []",
        Identifier { Name: var icon } when drawnIcons.Contains(icon) => "Lucide." + tables.IconName(icon),
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [] } => "Clock.Today",
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [var written] } when Text(written) is { } day && DateOnly.TryParse(day, CultureInfo.InvariantCulture, out var on) => $"new DateOnly({on.Year}, {on.Month}, {on.Day})",
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [var year, var month, var inMonth] } => $"new DateOnly({Value(year, scope)}, {(month is NumericLiteral { Value: var number } ? (number + 1).ToString(CultureInfo.InvariantCulture) : Value(month, scope))}, {Value(inMonth, scope)})",
        NewExpression { Callee: Identifier { Name: "Set" }, Arguments: var held } => held is [ArrayExpression { Elements: var first }] ? "[" + string.Join(", ", first.Select(e => Value(e!, scope))) + "]" : held is [var from] ? $"[.. {Value(from, scope)}]" : "[]",
        ArrayExpression { Elements: var values } => "[" + string.Join(", ", values.Select(e => Value(e!, scope))) + "]",
        ObjectExpression { Properties: [Property from, Property to] } when Key(from) == "from" && Key(to) == "to" => $"DateRange.Create({Value(from.Value, scope)}, {Value(to.Value, scope)})",
        CallExpression { Callee: MemberExpression { Object: var date, Property: Identifier { Name: "getFullYear" or "getMonth" } part }, Arguments: [] } => $"{Value(date, scope)}.{part.Name[3..].Replace("Full", "", StringComparison.Ordinal)}",
        CallExpression { Callee: Identifier { Name: "addDays" }, Arguments: [var since, var days] } => $"{Value(since, scope)}.AddDays({Value(days, scope)})",
        CallExpression { Callee: Identifier { Name: "format" }, Arguments: [var shown, var pattern] } when Days.TryGetValue(Text(pattern) ?? "", out var written) => $"$\"{{{Value(shown, scope)}:{written}}}\"",
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [MemberExpression { Object: Identifier { Name: var dated }, Property: Identifier { Name: var when_ } } itsDay] } when Held(kinds.GetValueOrDefault(dated), when_) == "DateOnly" => Value(itsDay, scope),
        NewExpression { Callee: Identifier { Name: "Date" }, Arguments: [Identifier { Name: var already }] } when kinds.GetValueOrDefault(already) == "DateOnly" => scope[already],
        CallExpression { Callee: MemberExpression { Object: var shown, Property: Identifier { Name: "toLocaleDateString" } }, Arguments: [_, ObjectExpression { Properties: var asks }] } => $"$\"{{{Value(shown, scope)}:{Written(asks)}}}\"",
        CallExpression { Callee: MemberExpression { Object: Identifier { Name: var cutWord }, Property: Identifier { Name: "slice" } }, Arguments: [NumericLiteral { Raw: "0" }, NumericLiteral { Raw: var letters }] } when kinds.GetValueOrDefault(cutWord) == "string" => $"{scope[cutWord]}[..{letters}]",
        MemberExpression { Object: var of_, Property: Identifier { Name: "label" }, Computed: false } when of_ is MemberExpression { Object: Identifier { Name: "chartConfig" }, Property: Identifier { Name: var word_ }, Computed: true } => $"ChartConfig[{scope[word_]}].Label!",
        CallExpression { Callee: MemberExpression { Object: var shown, Property: Identifier { Name: "toLocaleDateString" } } } => $"$\"{{{Value(shown, scope)}:d}}\"",
        CallExpression { Callee: MemberExpression { Object: var asked, Property: Identifier { Name: "has" or "includes" } }, Arguments: [var one] } => $"{Value(asked, scope)}.Contains({Value(one, scope)})",
        CallExpression { Callee: MemberExpression { Object: var joined, Property: Identifier { Name: "join" } }, Arguments: [var by] } => $"string.Join({Value(by, scope)}, {Value(joined, scope)})",
        CallExpression { Callee: MemberExpression { Object: var rows, Property: Identifier { Name: "filter" or "map" or "find" } what }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var row }], Body: var says }] } when says is not JsxElementOrFragment =>
            $"{Value(rows, scope)}.{what.Name switch { "filter" => "Where", "map" => "Select", _ => "First" }}({row} => {Value(says, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [row] = row })})",
        MemberExpression { Object: Identifier { Name: var sized }, Property: Identifier { Name: "length" or "size" } } when scope.ContainsKey(sized) && !scope.ContainsKey(sized + ".length") => $"{scope[sized]}.{(kinds.GetValueOrDefault(sized) is { } kept && (kept.StartsWith("List", StringComparison.Ordinal) || kept.StartsWith("HashSet", StringComparison.Ordinal)) ? "Count" : "Length")}",
        // On a phone a menu turns to where there is room by itself.
        ConditionalExpression { Test: Identifier { Name: "isMobile" }, Alternate: var desktop } => Value(desktop, scope),
        ConditionalExpression { Test: var test, Consequent: var yes, Alternate: var no } => $"({Truth(test, scope)} ? {Value(yes, scope)} : {Value(no, scope)})",
        CallExpression { Callee: Identifier { Name: var style }, Arguments: [] } when style.EndsWith("Style", StringComparison.Ordinal) => "Ui." + Pascal(style),
        CallExpression { Callee: Identifier { Name: "useHighlightedCode" }, Arguments: [var coloured, var language] } => $"Highlighter.HighlightCode({Value(coloured, scope)}, {Value(language, scope)})",
        CallExpression { Callee: MemberExpression { Object: var cut, Property: Identifier { Name: "split" } }, Arguments: [var at] } when Text(at) is { Length: 1 } mark => $"{Value(cut, scope)}.Split({Letter(mark)})",
        CallExpression { Callee: MemberExpression { Object: var begins, Property: Identifier { Name: "startsWith" } }, Arguments: [var with] } when Text(with) is { } start => $"{Value(begins, scope)}.StartsWith({(start.Length == 1 ? Letter(start) : Said(start) + ", StringComparison.Ordinal")})",
        CallExpression { Callee: MemberExpression { Object: var from, Property: Identifier { Name: "at" } }, Arguments: [NonUpdateUnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral { Raw: var back } }] } => $"{Value(from, scope)}[^{back}]",
        CallExpression { Callee: MemberExpression { Object: var tail, Property: Identifier { Name: "slice" } }, Arguments: [NumericLiteral { Raw: var skipped }] } => $"{Value(tail, scope)}[{skipped}..]",
        CallExpression { Callee: MemberExpression { Object: var text_, Property: Identifier { Name: "replace" } }, Arguments: [RegExpLiteral { RegExp.Pattern: var pattern, RegExp.Flags: "g" }, var by] } when Text(by) is { } instead => $"Regex.Replace({Value(text_, scope)}, @\"{pattern}\", {Said(instead)})",
        CallExpression { Callee: Identifier { Name: "String" }, Arguments: [var spelt] } => Value(spelt, scope),
        CallExpression { Callee: MemberExpression { Object: CallExpression { Callee: Identifier { Name: "String" }, Arguments: [var figure] }, Property: Identifier { Name: "padStart" } }, Arguments: [NumericLiteral { Raw: var places }, var zero] } when Text(zero) == "0" => $"({Value(figure, scope)}).ToString(\"D{places}\", CultureInfo.InvariantCulture)",
        CallExpression { Callee: MemberExpression { Object: Identifier { Name: "Array" }, Property: Identifier { Name: "from" } } } => Listed(node, scope) ?? throw new NotSupportedException("makes a list in a way that isn't known"),
        CallExpression { Callee: Identifier { Name: var chooser }, Arguments: [var given] } when chooses.ContainsKey(chooser) => $"{Pascal(chooser)}({Value(given, scope)})",
        _ when Text(node) is { } text => Said(text),
        NumericLiteral or BooleanLiteral => ((Literal)node).Raw,
        Identifier { Name: var name } when scope.TryGetValue(name, out var held) => held,
        MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member } } when scope.TryGetValue(of + "." + member, out var known) => known,
        MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member }, Computed: false } when scope.TryGetValue(of, out var row) => $"{row}.{Pascal(member)}",
        MemberExpression { Object: MemberExpression whole, Property: Identifier { Name: var inner }, Computed: false } => $"{Value(whole, scope)}.{Pascal(inner)}",
        MemberExpression { Object: MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member }, Computed: false }, Property: NumericLiteral { Raw: var nth_ }, Computed: true } when scope.TryGetValue($"{of}.{member}", out var held_) => $"{held_}[{nth_}]",
        MemberExpression { Object: Identifier { Name: var array }, Property: NumericLiteral { Raw: var at }, Computed: true } when scope.TryGetValue(array, out var several) => $"{several}[{at}]",
        BinaryExpression { Left: var left, Right: var right } sum when Sign(sum) is { } sign => $"{Value(left, scope)} {sign} {Value(right, scope)}",
        NonUpdateUnaryExpression { Operator: Operator.UnaryNegation, Argument: NumericLiteral { Raw: var minus } } => "-" + minus,
        CallExpression { Callee: MemberExpression { Object: var whole, Property: Identifier { Name: "slice" } }, Arguments: [NumericLiteral { Raw: "0" }, NumericLiteral { Raw: var few }] } => $"{Value(whole, scope)}.Take({few})",
        TemplateLiteral { Quasis: var words, Expressions: var given } => "$\"" + string.Concat(words.Select((w, i) => Filled(w.Value.Cooked!) + (i < given.Count ? Text(given[i]) is null && Value(given[i], scope) is var said && !(Literal(said) && said[0] != '$') ? "{" + said + "}" : Filled(Regex.Unescape(Value(given[i], scope)[1..^1])) : ""))) + "\"",
        CallExpression { Callee: MemberExpression { Object: var of, Property: Identifier { Name: "charAt" } }, Arguments: [NumericLiteral { Raw: "0" }] } => $"{Value(of, scope)}[..1]",
        CallExpression { Callee: Identifier { Name: "cn" }, Arguments: [var always, Identifier { Name: "className" }] } when Text(always) is { } first_ && scope.TryGetValue("className", out var more_) => $"$\"{first_} {{{more_}}}\"",
        CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var all } when all.All(a => Text(a) is not null || (a is Identifier { Name: "className" } && !scope.ContainsKey("className"))) => Said(string.Join(' ', all.Select(static a => Text(a)).OfType<string>())),
        Identifier { Name: var unsaid } when loose && Unsaid.TryGetValue(unsaid, out var left) => Left(left),
        _ => throw new NotSupportedException("holds " + (node is Identifier { Name: var unknown } ? unknown : node.Type.ToString())),
    };

    // Words as they stand in $"…".
    private static string Filled(string words) => words.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    private static string? Posted(Node node, Dictionary<string, string> scope) => node switch
    {
        CallExpression { Callee: MemberExpression { Object: NewExpression { Callee: Identifier { Name: "FormData" } } or Identifier, Property: Identifier { Name: "get" or "getAll" } reads } from, Arguments: [var name] }
            when (from.Object is NewExpression || scope.GetValueOrDefault(((Identifier)from.Object).Name) == "answers") && Text(name) is { } asked => $"answers.{Pascal(reads.Name)}({Said(asked)})",
        CallExpression { Callee: MemberExpression { Object: var several, Property: Identifier { Name: "join" } }, Arguments: [_] } => Posted(several, scope),
        MemberExpression { Object: Identifier { Name: var of }, Property: Identifier { Name: var member } } when scope.GetValueOrDefault($"{of}.{member}") is { } held && held.StartsWith("answers.Get", StringComparison.Ordinal) => held,
        Identifier { Name: var name } when scope.GetValueOrDefault("#" + name) is { } held => held,
        _ => null,
    };

    private string Left(string called)
    {
        var field = $"private const string {called} = \"…\";";
        if (!fields.Contains(field))
        {
            fields.Add(field);
        }

        return called;
    }

    private static string? Sign(BinaryExpression sum) => sum.Operator switch { Operator.Addition => "+", Operator.Subtraction => "-", Operator.Multiplication => "*", Operator.Remainder => "%", Operator.Division => "/", Operator.StrictEquality => "==", Operator.StrictInequality => "!=", Operator.LessThan => "<", Operator.GreaterThan => ">", Operator.LessThanOrEqual => "<=", Operator.GreaterThanOrEqual => ">=", Operator.LogicalAnd => "&&", Operator.LogicalOr => "||", _ => null };

    private static string Letter(string one) => one == "\n" ? "'\\n'" : one == "'" ? "'\\''" : $"'{one}'";

    // An element, or several without one around them.
    private string Whole(JsxElementOrFragment drawn, int indent, Dictionary<string, string> scope) => drawn switch
    {
        JsxFragment { Children: var several } when several.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space)).ToList() is [JsxElement only] => Markup(only, indent, scope),
        JsxFragment { Children: var several } => "(Component)(" + Inside(several, "(Component)(", indent, scope, isAlone: true) + ")",
        _ => Markup((JsxElement)drawn, indent, scope),
    };

    private string Markup(JsxElement element, int indent, Dictionary<string, string>? names = null, IEnumerable<JsxNode>? more = null, NodeList<JsxNode>? inside = null, bool isBare = false)
    {
        var scope = names ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var name = Name(element);
        at = element;
        if (name == "Markdown" && Solid(element) is [JsxExpressionContainer { Expression: TemplateLiteral { Expressions.Count: 0, Quasis: [var written_] } }])
        {
            // Text in Markdown's marks: its paragraphs, with what is bold and what is code in them.
            var pad = new string(' ', indent);
            return "Div[\n" + string.Join(",\n", written_.Value.Cooked!.Trim().Split("\n\n").Select(p => $"{pad}    P[" + string.Join(", ", Regex.Split(p, @"(\*\*[^*]+\*\*|`[^`]+`)").Where(static w => w.Length > 0)
                .Select(static w => w.StartsWith("**", StringComparison.Ordinal) ? $"Strong[{Said(w[2..^2])}]" : w[0] == '`' ? $"Markup.Code[{Said(w[1..^1])}]" : Said(w))) + "]")) + $"\n{pad}]";
        }

        if (name == "Dialog" && inside is null && Solid(element) is [JsxElement form] && Name(form) == "form" && Solid(form) is [JsxElement opener, JsxElement content] && Name(content) == "DialogContent")
        {
            // A form around the whole dialog: what it holds is in what opens, so there it stands, and lays out nothing of its own.
            formed = form;
            return Markup(element, indent, names, more, NodeList.From<JsxNode>([opener, content]));
        }

        if (name == "DialogContent" && formed is { } whole && inside is null)
        {
            formed = null;
            var held = $"Form.Model({Model(whole)}).OnSubmit(_ => {{ }}).Class(\"contents\")" + Inside(element.Children, "", indent + 4, scope);
            var start = Markup(element, indent, names, more, default(NodeList<JsxNode>));
            return $"{start}[\n{new string(' ', indent + 4)}{held}\n{new string(' ', indent)}]";
        }

        var attributes = (isBare ? more! : element.OpeningElement.Attributes.Concat(more ?? [])).ToList();
        var written = inside ?? element.Children;
        if (!helpers.ContainsKey(name) && beside?.ContainsKey(name) != true && name != "Questionnaire" && attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "items" }) is { Value: JsxExpressionContainer { Expression: Identifier or MemberExpression or CallExpression } offered } items)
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

        if (name is "Combobox" && attributes.OfType<JsxAttribute>().Any(static a => a.Name is JsxIdentifier { Name: "defaultValue" or "value" } && a.Value is JsxExpressionContainer { Expression: ArrayExpression }
                || a is { Name: JsxIdentifier { Name: "value" }, Value: JsxExpressionContainer { Expression: Identifier } }))
        {
            attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "multiple" } }); // several answers say it
        }

        if (name == "InputOTPSlot")
        {
            attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "index" } }); // where it stands says it
        }

        if (name == "Button" && Attribute(element, "onClick") is Identifier { Name: "toggleSidebar" })
        {
            // A button of one's own that folds the sidebar: the kit's own does, and draws that icon.
            attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "onClick" or "variant" } });
            (name, written) = ("SidebarTrigger", default);
        }

        attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "asChild" } }); // a trigger is always the button written in it
        if (attributes.OfType<JsxAttribute>().FirstOrDefault(static a => a.Name is JsxIdentifier { Name: "render" }) is { Value: JsxExpressionContainer { Expression: JsxElement drawn } } render)
        {
            attributes.Remove(render);
            attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "nativeButton" } });

            if (tables.Presses.Contains(name) && Name(drawn) is "button")
            {
                attributes.AddRange(drawn.OpeningElement.Attributes.Where(static a => a is not JsxAttribute { Name: JsxIdentifier { Name: "type" } })); // a press makes it a button
            }
            else if (tables.Links.Contains(name) && Name(drawn) is "a" or "Link")
            {
                attributes.AddRange(drawn.OpeningElement.Attributes); // an address makes it a link
            }
            else if (name == "Collapsible" && Name(drawn) is "SidebarMenuItem" or "SidebarGroup")
            {
                // One element in React; here the row holds what folds.
                var keyed = attributes.OfType<JsxAttribute>().Where(static a => a.Name is JsxIdentifier { Name: "key" }).ToList();
                attributes.RemoveAll(keyed.Contains);
                var folds = Markup(element, indent + 4, scope, attributes, written, isBare: true);
                return $"Ui.{Name(drawn)}{string.Concat(keyed.Concat(drawn.OpeningElement.Attributes.OfType<JsxAttribute>()).Select(a => Step(Name(drawn), a, scope)))}[\n{new string(' ', indent + 4)}{folds}\n{new string(' ', indent)}]";
            }
            else if (Name(drawn) is "CollapsibleTrigger" or "Label")
            {
                // A heading that folds what is under it is held by what folds it; words that label a control hold the label.
                var parted = Name(drawn) == "Label" ? (Out: element, In: drawn, Of: drawn.OpeningElement.Attributes.Cast<Node>().ToList(), On: attributes.Cast<Node>().ToList()) : (Out: drawn, In: element, Of: attributes.Cast<Node>().ToList(), On: drawn.OpeningElement.Attributes.Cast<Node>().ToList());
                var held = $"Ui.{Name(parted.In)}" + string.Concat(parted.Of.OfType<JsxAttribute>().Select(a => Step(Name(parted.In), a, scope)));
                held += Inside(written, held, indent + 4, scope);
                var holder = $"Ui.{Name(parted.Out)}" + string.Concat(parted.On.OfType<JsxAttribute>().Select(a => Step(Name(parted.Out), a, scope)));
                return held.Contains('\n', StringComparison.Ordinal) ? $"{holder}[\n{new string(' ', indent + 4)}{held}\n{new string(' ', indent)}]" : $"{holder}[{held}]";
            }
            else if (name is "QuestionnaireTitle" or "QuestionnaireDescription" || name.EndsWith("Trigger", StringComparison.Ordinal) || name.EndsWith("Close", StringComparison.Ordinal))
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
        var coloured = "";
        if (name == "a" && Attribute(element, "className") is CallExpression { Callee: Identifier { Name: "buttonVariants" }, Arguments: [ObjectExpression look] })
        {
            // A link that looks like a button: Rask's button is one when it is given an address.
            chain.Append("Ui.Button").Append(string.Concat(look.Properties.Select(static p => "." + Pascal(Text(((Property)p).Value)!))));
            attributes.RemoveAll(static a => a is JsxAttribute { Name: JsxIdentifier { Name: "className" } });
            name = "Button";
        }
        else if (Recharts.Contains(name) || (name == "Label" && labelIsRecharts))
        {
            chain.Append(Charts).Append(name);
            string? Said(string prop) => Text(Attribute(element, prop));
            if (Attribute(element, "data") is Identifier { Name: var charted } && kinds.TryGetValue(scope.GetValueOrDefault(charted, ""), out var rowType))
            {
                scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#row"] = rowType.TrimEnd('[', ']') };
                var axis = new List<JsxElement>();
                Walk(element, axis);
                if (axis.Find(static e => Name(e) is "XAxis" or "PolarAngleAxis" && Text(Attribute(e, "dataKey")) is not null) is { } named)
                {
                    scope["#label"] = Held(scope["#row"], Text(Attribute(named, "dataKey"))!) ?? "string";
                }
            }

            // A tooltip that names a slice by a member (nameKey="month"), where every pie has rows of its own: each pie says it, of its rows.
            if (name == "PieChart")
            {
                var within = new List<JsxElement>();
                Walk(element, within);
                var pies = within.Where(static e => Name(e) == "Pie").ToList();
                // The rows stand on the pies, and what else is in the chart reads them too.
                if (!scope.ContainsKey("#row") && pies.Select(pie => Attribute(pie, "data") is Identifier { Name: var own } ? kinds.GetValueOrDefault(scope.GetValueOrDefault(own, ""))?.TrimEnd('[', ']') : null).Distinct().ToList() is [{ } slice])
                {
                    scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#row"] = slice };
                }

                if (within.Find(static e => Name(e) == "ChartTooltipContent") is { } tells && Text(Attribute(tells, "nameKey")) is { } called && pies.Count > 0
                    && pies.TrueForAll(pie => Attribute(pie, "nameKey") is null && Attribute(pie, "data") is Identifier { Name: var own } && Held(kinds.GetValueOrDefault(scope.GetValueOrDefault(own, ""))?.TrimEnd('[', ']'), called) is not null))
                {
                    scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#nameKey"] = called };
                }
            }
            else if (name == "Pie" && scope.TryGetValue("#nameKey", out var slices))
            {
                coloured = $".NameKey(({scope["#row"]} row) => row.{Pascal(slices)})";
            }

            if (Said("dataKey") is { } reads && Held(scope.GetValueOrDefault("#row"), reads) is { } type)
            {
                scope = new Dictionary<string, string>(scope, StringComparer.Ordinal) { ["#reads"] = type };
            }

            // recharts reads `fill` off a row by itself.
            if (name is "Pie" or "Bar" or "RadialBar" && Attribute(element, "fill") is null && Held(scope.GetValueOrDefault("#row"), "fill") is not null)
            {
                coloured += $".Fill(({scope["#row"]} row) => row.Fill)";
            }
        }
        else if (beside?.TryGetValue(name, out var neighbour) == true)
        {
            chain.Append(neighbour);
        }
        else if (!helpers.ContainsKey(name) && tables.Parts.ContainsKey(name) && !tables.Later.Contains(name) && !drawnIcons.Contains(name))
        {
            chain.Append("Ui.").Append(name);
        }
        else if (name == "React.Fragment")
        {
            return "(Component)(" + Inside(written, "(Component)(", indent, scope, isAlone: true) + ")"; // its key is React's: a row of these has no element to key
        }
        else if (name == "TextareaAutosize")
        {
            (name, _) = ("textarea", chain.Append("Textarea.Of<string>()")); // `field-sizing-content` lets the browser's own grow
        }
        else if (name.Split('.') is [var holder, var member] && scope.TryGetValue(holder, out var of))
        {
            chain.Append(CultureInfo.InvariantCulture, $"{of}.{Pascal(member)}"); // <item.icon />
        }
        else if (helpers.TryGetValue(name, out var helper))
        {
            return Framed(helper, attributes, written, scope, indent) ?? Rows(helper, attributes, written, scope, indent) ?? Typed(helper, attributes, scope) ?? Helper(helper, attributes, scope, indent);
        }
        else if (name == "Dot" && Regex.IsMatch(source, @"\bDot\b[^}]*\} from ""recharts"""))
        {
            chain.Append("Circle.Class(\"recharts-dot\")"); // all that recharts' own draws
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
            chain.Append(name == "form" ? $"Form.Model({Model(element)}).OnSubmit(_ => {{ }})" : name == "text" ? "SvgText" : name == "path" ? "SvgPath" : Pascal(name));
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
        var (aria, data) = (new List<string>(), new List<string>());

        // A row's key first, as Rask reads it; what an assistive or a data attribute says last.
        foreach (var attribute in attributes.OrderBy(static a => a is JsxAttribute { Name: JsxIdentifier { Name: var n } } ? n == "key" ? 0 : n is "variant" or "size" ? 1 : n is "value" or "defaultValue" ? 2 : n.StartsWith("data-", StringComparison.Ordinal) || n.StartsWith("aria-", StringComparison.Ordinal) ? 4 : 3 : 3))
        {
            if (name == "ComboboxItem" && attribute is JsxAttribute { Name: JsxIdentifier { Name: "value" }, Value: JsxExpressionContainer { Expression: Identifier { Name: var row } } }
                && element.Children.Any(c => c is JsxExpressionContainer { Expression: Identifier { Name: var shown } } && shown == row))
            {
                chain.Append(CultureInfo.InvariantCulture, $".Value({scope.GetValueOrDefault(row, row)})"); // written out whole, the row is words: its own value
                continue;
            }

            // The later of two steps of one name is the one that holds, so what several attributes say of aria, or of data, is one step.
            if (attribute is JsxAttribute { Name: JsxIdentifier { Name: var spoken } } one && (spoken.StartsWith("aria-", StringComparison.Ordinal) || spoken.StartsWith("data-", StringComparison.Ordinal)))
            {
                (spoken[0] == 'a' ? aria : data).Add(Indented(Step(name, one, scope), indent));
                continue;
            }

            chain.Append(attribute is JsxAttribute said ? Indented(Step(name, said, scope), indent) : attribute is JsxSpreadAttribute { Argument: Identifier { Name: var given } } && (given == spreads || handed.ContainsKey(given)) ? name == "Sidebar" && passes.Length > 0 ? passes : scope.ContainsKey("className") && !attributes.OfType<JsxAttribute>().Any(static a => a.Name is JsxIdentifier { Name: "className" }) ? ".Class(Class)" : name is "Rectangle" or "Sector" ? $".Props({handed[given]})" : "" : throw new NotSupportedException("spreads props"));
        }
        chain.Append(Paired(data)).Append(Paired(aria));

        chain.Append(coloured);
        return chain + Inside(written, chain.ToString(), indent, scope);
    }

    // .Aria("label", "Wrap lines") and .Aria("pressed", …) as .Aria(("label", "Wrap lines"), ("pressed", …)).
    private static string Paired(List<string> steps)
    {
        steps.RemoveAll(static s => s.Length == 0);
        return steps.Count < 2 ? string.Concat(steps) : $"{steps[0][..steps[0].IndexOf('(', StringComparison.Ordinal)]}({string.Join(", ", steps.Select(static s => s[s.IndexOf('(', StringComparison.Ordinal)..] is var pair && pair.StartsWith("((", StringComparison.Ordinal) ? pair[1..^1] : pair))})";
    }

    private static List<JsxNode> Solid(JsxElement element) => [.. element.Children.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space))];

    private string Inside(IEnumerable<Node> written, string chain, int indent, Dictionary<string, string> scope, bool isAlone = false)
    {
        var children = written.SelectMany(child => child is JsxElement wrapper && tables.Nothing.Contains(Name(wrapper)) ? wrapper.Children.Cast<Node>() : new[] { child }).Select(child => Child(child, indent + 4, scope)).Where(static c => c is not null).ToList();
        if (children.Count == 0)
        {
            return "";
        }

        for (var i = children.Count - 1; i > 0; i--)
        {
            if (Spoken(children[i - 1]!) is { } one && Spoken(children[i]!) is { } two && (Literal(children[i - 1]!) || Literal(children[i]!)))
            {
                children[i - 1] = Joined(one, two);
                children.RemoveAt(i);
            }
        }

        if (isAlone)
        {
            // Several with no element around them are a list, and rows among them are spread into it.
            children = [.. children.Select(static c => Regex.IsMatch(c!, @"\A(?:[\w.]+|\([\w.]+ \?\? \[\]\))\.Select\(") ? ".. " + c : c)];
        }

        var flat = string.Join(", ", children);
        var oneLine = children.TrueForAll(static c => !c!.Contains('\n', StringComparison.Ordinal)) && flat.Length + chain.Length + indent < 130 && children.Count <= 3 && !children.Exists(static c => c!.Contains('[', StringComparison.Ordinal));
        var pad = new string(' ', indent + 4);
        return oneLine ? $"[{flat}]" : $"[\n{pad}{string.Join(",\n" + pad, children)}\n{new string(' ', indent)}]";
    }

    // Words beside words, with values in them, are one sentence: $"Page {n} of 3".
    private static bool Literal(string code) => Regex.IsMatch(code, @"\A\$?""(?:[^""\\]|\\.)*""\z");

    // Words, or what a property of the example says in words or a number.
    private string? Spoken(string code) => Literal(code) ? code : fields.Exists(f => Regex.IsMatch(f, $@" (?:string\??|int|double) {Regex.Escape(code)} \{{")) ? $"$\"{{{code}}}\"" : null;

    private static string Joined(string one, string two)
    {
        var filled = one[0] == '$' || two[0] == '$';
        return (filled ? "$\"" : "\"") + Bare(one) + Bare(two) + "\"";

        string Bare(string code) => code[0] == '$' ? code[2..^1] : filled ? code[1..^1].Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal) : code[1..^1];
    }

    // { month: "short", day: "numeric", year: "numeric" }, as an American reads it.
    private static string Written(NodeList<Node> asks)
    {
        var said = asks.OfType<Property>().ToDictionary(static p => Key(p), static p => Text(p.Value), StringComparer.Ordinal);
        var day = string.Join(' ', new[] { said.GetValueOrDefault("month") switch { "short" => "MMM", "long" => "MMMM", _ => null }, said.ContainsKey("day") ? "%d"[(said.ContainsKey("month") ? 1 : 0)..] : null }.OfType<string>());
        return string.Join(", ", new[] { said.GetValueOrDefault("weekday") switch { "short" => "ddd", "long" => "dddd", _ => null }, day.Length == 0 ? null : day, said.ContainsKey("year") ? "yyyy" : null }.OfType<string>());
    }

    // (value) => value.slice(0, 3), (value) => { const date = new Date(value); return date.toLocaleDateString(…) }: of what the axis reads.
    private string Format(Node arrow, string type, Dictionary<string, string> scope)
    {
        if (arrow is not ArrowFunctionExpression { Params: [Identifier { Name: var given }], Body: var does })
        {
            throw new NotSupportedException("writes a value in a way that isn't known");
        }

        var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [given] = given };
        kinds[given] = type;
        if (does is BlockStatement { Body: var lines })
        {
            foreach (var kept in lines.OfType<VariableDeclaration>().SelectMany(static v => v.Declarations))
            {
                inner[((Identifier)kept.Id).Name] = Value(kept.Init!, inner);
                kinds[((Identifier)kept.Id).Name] = type;
            }

            does = lines[^1] is ReturnStatement { Argument: { } last } ? last : throw new NotSupportedException("writes a value in a way that isn't known");
        }

        return $"({type} {given}) => {Value(does, inner)}";
    }

    // shape={({ index, ...props }) => …}, content={({ viewBox }) => …}: a function that draws a mark or a name, told where it stands.
    private string Drawn(string element, string prop, ArrowFunctionExpression draws, Dictionary<string, string> scope)
    {
        var (told, members) = Told.TryGetValue($"{element}.{prop}", out var known) ? known : throw new NotSupportedException($"draws the {prop} of {element} itself");
        var inner = new Dictionary<string, string>(scope, StringComparer.Ordinal);
        var row = scope.GetValueOrDefault("#row");
        void Hold(string holder)
        {
            foreach (var member in members)
            {
                inner[holder + member] = $"{told}.{Pascal(member)}";
            }

            inner[holder + "payload"] = $"{told}.Payload<{row ?? "?"}>()";
        }

        if (draws.Params is [ObjectPattern { Properties: var takes }])
        {
            foreach (var one in takes)
            {
                if (one is RestElement { Argument: Identifier { Name: var rest } })
                {
                    handed[rest] = told;
                    Hold(rest + ".");
                    continue;
                }

                var name = Key(one);
                inner[name] = name switch { "viewBox" => told, "payload" => $"{told}.Payload<{row ?? throw new NotSupportedException("reads rows that aren't known")}>()", _ when members.Contains(name) => $"{told}.{Pascal(name)}", _ => throw new NotSupportedException($"is told {name} of {element}") };
                kinds[name] = name switch { "index" => "int", "payload" => row!, "textAnchor" or "viewBox" => "", _ => "number" };
            }
        }
        else
        {
            // (value, name, item, index) => …
            foreach (var (one, name) in draws.Params.Cast<Identifier>().Zip(["value", "name", "item", "index"]))
            {
                inner[one.Name] = name == "item" ? told : $"{told}.{Pascal(name)}";
                kinds[one.Name] = name switch { "index" => "int", "value" => "number", _ => "" };
                if (name == "item")
                {
                    inner[one.Name + ".payload"] = $"{told}.Payload<{row}>()";
                }
            }
        }

        Node drawn = draws.Body;
        if (drawn is BlockStatement { Body: var lines })
        {
            foreach (var kept in lines.OfType<VariableDeclaration>().SelectMany(static v => v.Declarations))
            {
                var name = ((Identifier)kept.Id).Name;
                inner[name] = Value(kept.Init!, inner);
                kinds[name] = kept.Init is MemberExpression { Object: Identifier { Name: var list }, Computed: true } && scope.TryGetValue(list, out var field) ? kinds.GetValueOrDefault(field, "").TrimEnd('[', ']') : "number";
            }

            // if (index === activeIndex) { return … } return …
            if (lines.Where(static l => l is not VariableDeclaration).ToList() is [IfStatement { Test: var asked, Consequent: BlockStatement { Body: [ReturnStatement { Argument: JsxElement so }] } }, ReturnStatement { Argument: JsxElement or_ }])
            {
                return $"{told} => {Truth(asked, inner)}\n    ? (Component){Markup(so, 4, inner)}\n    : {Markup(or_, 4, inner)}";
            }

            // if (viewBox && "cx" in viewBox) { return … }: there is always one here.
            drawn = lines[^1] is ReturnStatement { Argument: { } last } ? last : lines is [IfStatement { Consequent: BlockStatement { Body: [ReturnStatement { Argument: { } only }] } }] ? only : throw new NotSupportedException($"draws the {prop} of {element} in a way that isn't known");
        }

        return $"{told} => " + drawn switch
        {
            JsxElementOrFragment whole => Whole(whole, 0, inner),
            ConditionalExpression { Test: var test, Consequent: JsxElement yes, Alternate: JsxElement no } => $"{Truth(test, inner)}\n    ? {Markup(yes, 4, inner)}\n    : {Markup(no, 4, inner)}",
            _ => throw new NotSupportedException($"draws the {prop} of {element} in a way that isn't known"),
        };
    }

    // A number among a chart's words, which are drawn as words.
    private bool IsFigure(Node node) => node switch
    {
        Identifier { Name: var name } => kinds.GetValueOrDefault(name) == "number",
        MemberExpression { Object: Identifier { Name: var row }, Property: Identifier { Name: var member }, Computed: false } => kinds.GetValueOrDefault(row) is { Length: > 0 } type && Held(type, member) is "int" or "double",
        _ => false,
    };

    // What is said of a part of recharts', or of shadcn's in a chart.
    private string? ChartStep(string element, string name, Node? value, Dictionary<string, string> scope)
    {
        var (isPart, row) = (Recharts.Contains(element) || element == "Label", scope.GetValueOrDefault("#row"));
        string Read(string member) => $"({row ?? throw new NotSupportedException("reads rows that aren't known")} row) => row.{Pascal(member)}";
        switch (name)
        {
            case "content" when value is JsxElement drawn: return $".Content({Markup(drawn, 0, scope)})";
            case "nameKey" when !isPart && scope.ContainsKey("#nameKey"): return "";
            case "nameKey" or "labelKey" when Text(value) is { } key && !isPart: return Held(row, key) is "string" ? $".{Pascal(name)}({Read(key)})" : $".{Pascal(name)}({Said(key)})";
            case "formatter" when !isPart && value is ArrowFunctionExpression told: return $".Formatter({Drawn(element, name, told, scope)})";
            // (_, payload) => chartConfig[payload?.[0].dataKey].label
            case "labelFormatter" when value is ArrowFunctionExpression { Params: [Identifier, Identifier { Name: var lines }], Body: BlockStatement { Body: [ReturnStatement { Argument: { } heading }] } }:
                return $".LabelFormatter(row => {Value(heading, new Dictionary<string, string>(scope, StringComparer.Ordinal) { [lines] = "row.Payload" })})";
            case "labelFormatter": return $".LabelFormatter({Format(value!, scope.GetValueOrDefault("#label") ?? "string", scope)})";
            case "cursor" or "hideLabel" or "hideIndicator" or "hideIcon" when !isPart: return value is null or BooleanLiteral { Value: true } ? $".{Pascal(name)}()" : $".{Pascal(name)}(false)";
            case "defaultIndex" when value is NumericLiteral { Raw: var first }: return $".DefaultIndex({first})";
            case "config": return $".Config({Value(value!, scope)})";
        }

        if (!isPart)
        {
            return null;
        }

        switch (name, value)
        {
            case ("accessibilityLayer", null) or ("type", StringLiteral { Value: "category" or "linear" }) or ("gridType", StringLiteral { Value: "polygon" }): return ""; // as it is
            case ("shape" or "dot" or "label" or "tick" or "content", ArrowFunctionExpression draws): return $".{Pascal(name)}({Drawn(element, name, draws, scope)})";
            case ("shape", Identifier { Name: var kept }) when marks.TryGetValue(kept, out var draws): return $".Shape({Drawn(element, name, draws, scope)})";
            // dataKey={activeChart}: the member the page has chosen, by its name.
            case ("dataKey", Identifier { Name: var chosen }) when kinds.GetValueOrDefault(chosen) == "string" && Figures(row) is [.. var others, var otherwise] && others.Length > 0:
                return $".DataKey(({row} row) => {scope[chosen]} switch {{ {string.Concat(others.Select(static o => $"\"{char.ToLowerInvariant(o[0])}{o[1..]}\" => row.{o}, "))}_ => row.{otherwise} }}, {scope[chosen]})";
            case ("strokeDasharray", NumericLiteral { Raw: var dashes }) when element is "Rectangle" or "Sector": return $".StrokeDasharray({Said(dashes)})";
            case ("dataKey" or "nameKey", _) when Text(value) is { } member: return $".{Pascal(name)}({Read(member)})";
            case ("tickFormatter" or "formatter", ArrowFunctionExpression): return $".{Pascal(name)}({Format(value, scope.GetValueOrDefault("#reads") ?? "string", scope)})";
            case ("margin", ObjectExpression { Properties: var sides }): return $".Margin({string.Join(", ", sides.OfType<Property>().Select(p => $"{Key(p)}: {Value(p.Value, scope)}"))})";
            case ("dot" or "activeDot", ObjectExpression { Properties: var looks }): return $".{Pascal(name)}({string.Join(", ", looks.OfType<Property>().Select(p => $"{Key(p)}: {Value(p.Value, scope)}"))})";
            case ("radius" or "polarRadius", ArrayExpression { Elements: var several }): return $".{Pascal(name)}({string.Join(", ", several.Select(e => Value(e!, scope)))})";
            // PolarGrid.Circle would be the markup's own <circle>, which every component has.
            case ("gridType", _) when Text(value) is { } grid: return $".GridType(Chart.GridType.{Pascal(grid)})";
            case ("type" or "layout" or "stackOffset", _) when Text(value) is { } word: return "." + Pascal(word);
            case ("position", _) when Text(value) is { } where: return $".Position({Charts}LabelPosition.{Pascal(where)})";
            case ("orientation", _) when Text(value) is { } side: return $".Orientation({Charts}Orientation.{Pascal(side)})";
            case ("className", _): return null;
            case ("key", _): return null;
            case (_, null): return $".{Pascal(name)}()";
            case (_, BooleanLiteral { Value: var truth }): return truth ? $".{Pascal(name)}()" : $".{Pascal(name)}(false)";
            case (_, ArrowFunctionExpression): throw new NotSupportedException($"draws the {name} of {element} itself");
            default: return $".{Pascal(name)}({Value(value, scope)})";
        }
    }

    private string Step(string element, JsxAttribute attribute, Dictionary<string, string> scope)
    {
        var name = ((JsxIdentifier)attribute.Name).Name;
        var value = attribute.Value is JsxExpressionContainer { Expression: var inner } ? inner : attribute.Value;
        at = attribute;
        if ((element.StartsWith("Chart", StringComparison.Ordinal) || Recharts.Contains(element) || (element == "Label" && labelIsRecharts)) && ChartStep(element, name, value, scope) is { } charted)
        {
            return charted;
        }

        if (beside?.ContainsKey(element) == true && name != "key")
        {
            if (name != "className" && shapes_?.GetValueOrDefault(element)?.Props.Any(p => p.Name == name) != true)
            {
                throw new NotSupportedException($"hands {element} a {name}, which it only passes on (...props)");
            }

            return name == "className" ? $".Class({Value(value!, scope)})" : shapes_?.GetValueOrDefault(element)?.Passed.FirstOrDefault(p => p.Name == name) is { } passed ? $".{Pascal(name)}({passed.Type}.{Pascal(Text(value)!)})" : $".{Pascal(name)}({Value(value!, scope)})";
        }

        // SVG: a number is one, a length with a unit is a text.
        if ((element is "linearGradient" or "stop" or "text" or "tspan" or "Dot" || (drawnIcons.Contains(element) && name is "x" or "y" or "width" or "height" or "fill" or "stroke")) && name is not ("className" or "key"))
        {
            return element is "text" && name is "cx" or "cy" || value is MemberExpression { Object: Identifier { Name: var rest }, Property: Identifier { Name: var unsaid } } && handed.ContainsKey(rest) && !scope.ContainsKey($"{rest}.{unsaid}") ? "" // says nothing on it, or recharts says none
                : $".{Pascal(name)}({Value(value!, scope)})";
        }

        // A drawing of the page's own: viewBox="0 0 100 86", d={areaPath}, opacity="0.28".
        if (element == "svg" && name == "xmlns")
        {
            return ""; // the browser knows
        }

        if (element is "svg" or "path" or "rect" && name is not ("className" or "key" or "role") && !name.StartsWith("aria-", StringComparison.Ordinal))
        {
            var said_ = Value(value!, scope);
            return $".{Pascal(name)}({(Text(value!) is null && scope.ContainsValue(said_) && !Literal(said_) ? $"$\"{{{said_}}}\"" : said_)})";
        }

        if (element == "InputOTP" && name == "pattern" && value is Identifier { Name: var made })
        {
            return made switch { "REGEXP_ONLY_DIGITS" => ".Digits", "REGEXP_ONLY_CHARS" => ".Chars", _ => ".DigitsAndChars" };
        }

        if (element.StartsWith("Questionnaire", StringComparison.Ordinal))
        {
            switch (name)
            {
                case "items" or "item": return $".{Pascal(name)}({Value(value!, scope)})";
                case "defaultItem": return $".DefaultItem({Said(Text(value)!)})";
                case "defaultChecked": return ".DefaultChecked()";
                case "defaultValue": return $".DefaultValue({Value(value!, scope)})";
                case "shortcuts" when Text(value) is { } keys: return $".Shortcuts(Ui.QuestionnaireShortcutMode.{Pascal(keys)})";
            }
        }

        if (name == "defaultValue" && value is ArrayExpression { Elements: var several })
        {
            if (element == "Combobox")
            {
                return $".Value(new[] {{ {string.Join(", ", several.Select(e => Value(e!, scope)))} }})";
            }

            return $".Value({string.Join(", ", several.Select(e => Value(e!, scope)))})";
        }

        // What shadcn hands on to Embla: opts={{ align: "start", loop: true }}, plugins={[Autoplay({ delay: 2000 })]}, the plugin written there or kept in a ref.
        if (element == "Carousel" && name == "opts" && value is ObjectExpression { Properties: var options })
        {
            return string.Concat(options.OfType<Property>().Select(o => (Key(o), o.Value) switch
            {
                ("align", _) when Text(o.Value) is "start" or "center" or "end" => Text(o.Value) == "center" ? "" : $".Align(Ui.Align.{Pascal(Text(o.Value)!)})",
                ("loop", BooleanLiteral { Value: var loops }) => loops ? ".Loop()" : "",
                var (option, _) => throw new NotSupportedException($"asks Embla for {option}"),
            }));
        }

        if (element == "Carousel" && name == "plugins")
        {
            return Regex.Match(source, @"Autoplay\(\{\s*delay: (\d+)(?:,\s*stopOnInteraction: true)?,?\s*\}\)") is { Success: true } plays && Regex.Count(source, @"\bAutoplay\(") == 1
                ? $".Autoplay({plays.Groups[1].Value})" : throw new NotSupportedException("has a plugin of Embla's that is not Autoplay");
        }

        // It waits under the pointer by itself.
        if (element == "Carousel" && name is "onMouseEnter" or "onMouseLeave" && value is MemberExpression { Property: Identifier { Name: "stop" or "reset" } })
        {
            return "";
        }

        // defaultValue={countries[0]}: a row's own value, which is what the rows of the list are told apart by.
        if (name == "defaultValue" && element is "Combobox" or "Select" && value is MemberExpression { Object: Identifier { Name: var listed }, Computed: true } && rowsOf.Contains(listed))
        {
            return $".Value({Value(value, scope)}.Value)";
        }

        if (name == "style" && value is ObjectExpression { Properties: var rules } && rules.All(static r => Text(((Property)r).Value) is not null))
        {
            return $".Style({Said(string.Join(';', rules.Select(static r => $"{(Key(r).StartsWith("--", StringComparison.Ordinal) ? Key(r) : Kebab(Key(r)))}:{Text(((Property)r).Value)}")))})";
        }

        if (name == "style" && value is ObjectExpression { Properties: var worked } && worked.All(static r => ((Property)r).Value is TemplateLiteral or StringLiteral))
        {
            return $".Style($\"{string.Join(';', worked.Select(r => $"{(Key(r).StartsWith("--", StringComparison.Ordinal) ? Key(r) : Kebab(Key(r)))}:{(Text(((Property)r).Value) is { } fixed_ ? Filled(fixed_) : Value(((Property)r).Value, scope)[2..^1])}"))}\")";
        }

        // The month of today, whatever is chosen; one a press turned to goes with the day the press chose.
        if (element == "Calendar" && name == "month" && value is Identifier { Name: var turned } && Regex.IsMatch(source, $@"\[{turned}, \w+\] = React\.useState(?:<\w+>)?\(\s*new Date\(new Date\(\)\.getFullYear\(\), new Date\(\)\.getMonth\(\), 1\)"))
        {
            return ".Month(Clock.Today)";
        }

        if (element == "Calendar" && name is "mode" or "month" or "defaultMonth" or "onMonthChange" && element == "Calendar")
        {
            return ""; // the member bound says what is picked, and the month is that of what is
        }

        if (element == "Calendar" && name is "modifiers" or "modifiersClassNames")
        {
            return name == "modifiers" ? "" : Marked((ObjectExpression)value!);
        }

        if (value is ArrowFunctionExpression { Body: CallExpression { Callee: Identifier { Name: "setTheme" }, Arguments: [StringLiteral { Value: var theme }] } })
        {
            return $".Attributes((\"onclick\", \"Rask.appearance = '{theme}'\"))"; // the browser's own to do, so it answers before the page is live
        }

        if (value is ArrowFunctionExpression or Identifier && Regex.IsMatch(name, "^on[A-Z]"))
        {
            return $".{Pascal(name switch { "onCheckedChange" when element == "Checkbox" => name, "onCheckedChange" or "onValueChange" => "onChange", _ => name })}({Handler(value, scope)})";
        }

        if (value is ConditionalExpression { Test: Identifier { Name: "isMobile" }, Alternate: var wide })
        {
            value = wide;
        }

        if (value is Identifier { Name: "isMobile" })
        {
            return ""; // what only a phone has
        }

        var text = Text(value) ?? value switch { null => "true", NumericLiteral n => n.Raw, BooleanLiteral b => b.Raw, _ => null };
        var given = value is null ? "true" : Value(value, scope);
        var quoted = text is null ? given : Said(text);
        var isPlain = tables.Plain.Contains(element);
        if (text is null && value is not ConditionalExpression { Test: Identifier { Name: "isMobile" } } && name is "variant" or "size" or "orientation" or "side" or "align" or "type" or "status" && value is not null && text is null)
        {
            return value is ConditionalExpression && tables.Parts.GetValueOrDefault(element)?.Choices().FirstOrDefault(a => a.Name == name) is { } among && Either(value) is { } either ? $".{Pascal(name)}({either})" : Chosen(element, name, given);

            // index === 2 ? "highlighted" : "default": one choice or the other.
            string? Either(Node side) => side is ConditionalExpression { Test: var asks, Consequent: var yes, Alternate: var no } ? Either(yes) is { } one && Either(no) is { } two ? $"{Truth(asks, scope)} ? {one} : {two}" : null
                : side is Identifier { Name: "undefined" } or NonUpdateUnaryExpression { Operator: Operator.Void } ? "null"
                : Text(side) is { } word && among.Values.Any(v => v.Value == word) ? word == among.Default ? "null" : $"Ui.{element}{Pascal(name)}.{Pascal(word)}" : null;
        }

        if (value is not null && text is null && IsTruth(value) && (name.StartsWith("data-", StringComparison.Ordinal) || name.StartsWith("aria-", StringComparison.Ordinal)))
        {
            quoted = $"{(given.Contains(' ', StringComparison.Ordinal) ? $"({given})" : given)} ? \"true\" : \"false\"";
        }

        return name switch
        {
            "title" when element == "Collapsible" => $".Attributes((\"title\", {(text is null ? Value(value!, scope) : Said(text))}))",
            "type" when element == "ToggleGroup" => "", // of one answer, as it is without `Multiple`
            "modal" when text is "true" or "false" => text == "true" ? "" : ".Modal(false)",
            "disablePointerDismissal" or "showSwipeHandle" or "snapToSequentialPoints" when text == "true" => $".{Pascal(name)}()",
            "swipeDirection" when given.Trim('"') is var way => way == "down" ? "" : $".SwipeDirection(Ui.SwipeDirection.{Pascal(way)})",
            "snapPoints" => $".SnapPoints({given})",
            "autoHighlight" when element == "Combobox" => "", // the first row always is
            "captionLayout" when text == "dropdown" => ".Dropdown()",
            "showWeekNumber" or "fixedWeeks" => $".{Pascal(name)}()",
            "disabled" when element == "Calendar" => $".Unavailable({given})",
            "numberOfMonths" => $".NumberOfMonths({given})",
            "heading" or "pattern" => $".{Pascal(name)}({quoted})",
            "step" when element is "Input" or "InputGroupInput" => "",
            "defaultOpen" when text is null => $".Open({given})",
            "value" when element is "ComboboxItem" && value is Identifier { Name: var whole } && records.Contains(whole) => $".Value({given}.Value){(scope.TryGetValue("#text", out var called) ? $".Text({given}.{called})" : "")}",
            "anchor" or "ref" when given.Length == 0 => "",
            "showClear" or "showTrigger" or "showRemove" or "withHandle" => text == "true" ? $".{Pascal(name)}()" : $".{Pascal(name)}(false)",
            "delay" or "closeDelay" or "spacing" => $".{Pascal(name)}({given})",
            "step" when element == "Slider" => $".Step({given})",
            "defaultSize" or "minSize" or "maxSize" when text?.EndsWith('%') == true => $".{Pascal(name)}({text[..^1]})", // hundredths of the group
            "pressed" or "defaultPressed" => text == "true" ? ".Pressed()" : text == "false" ? ".Pressed(false)" : $".Pressed({given})",
            "alignItemWithTrigger" => text == "true" ? "" : $".AlignItemWithTrigger({given})",
            "key" => $".Key({given})",
            "defaultChecked" when text is null && element is "Checkbox" or "Switch" && value is MemberExpression { Object: Identifier { Name: var of_ } } && records.Contains(of_) => $".Checked({given})",
            "checked" or "indeterminate" when text is null => $".{Pascal(name)}({given})",
            "className" => Classes(quoted) is var left_ && left_.Trim('"').Length == 0 ? "" : $".Class({left_})",
            "variant" or "size" or "orientation" when tables.Parts.GetValueOrDefault(element)?.Choices().FirstOrDefault(a => a.Name == name)?.Default == text => "",
            "variant" or "size" or "orientation" when tables.Parts.GetValueOrDefault(element)?.Defaults.GetValueOrDefault(name) == text => "",
            "orientation" when text!.Contains('|', StringComparison.Ordinal) => text.Contains("vertical", StringComparison.Ordinal) ? ".Vertical" : "", // a line that names both
            "variant" when text!.Contains('|', StringComparison.Ordinal) => "." + Pascal(text.Split('|')[1].Trim()), // a block of the text that names every choice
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
            "type" when element is "Button" or "InputGroupButton" or "AttachmentAction" => text == "button" ? "" : "." + Pascal(text!),
            "type" when element is "Input" or "SidebarInput" or "InputGroupInput" && tables.InputTypes.TryGetValue(text!, out var type) => $".Type(InputType.{type})",
            "defaultChecked" when element is not ("Checkbox" or "Switch") => "", // shadcn's slip: a label has none
            "disabled" or "required" or "defaultChecked" or "readOnly" => text == "true" ? "." + (name == "defaultChecked" ? "Checked" : Pascal(name)) + "()" : text == "false" ? "" : text is null && name != "defaultChecked" ? $".{Pascal(name)}({given})" : throw new NotSupportedException($"{name} is an expression"),
            "rows" => $".Rows({text})",
            "autoComplete" => $".Autocomplete({quoted})",
            "role" => $".Role({quoted})",
            _ when name.StartsWith("aria-", StringComparison.Ordinal) => isPlain ? $".Aria((\"{name[5..]}\", {quoted}))" : $".Aria(\"{name[5..]}\", {quoted})",
            "data-icon" => "", // the button marks its icons by where they stand
            _ when name.StartsWith("data-", StringComparison.Ordinal) && value is Identifier { Name: var nth_ } && kinds.GetValueOrDefault(nth_) == "int" => $".Data(\"{name[5..]}\", $\"{{{given}}}\")",
            _ when name.StartsWith("data-", StringComparison.Ordinal) => isPlain ? $".Data((\"{name[5..]}\", {quoted}))" : $".Data(\"{name[5..]}\", {quoted})",
            "keepMounted" when element.EndsWith("CollapsibleContent", StringComparison.Ordinal) => "", // what is folded is always there
            "rel" => $".Rel({quoted})",
            // A choice of the part's own: state="error", side="top".
            // A yes or a number the part takes: wrap, lineNumbers={numbered}, startLine={995}.
            _ when tables.Parts.GetValueOrDefault(element)?.Truths.ContainsKey(name) == true => text == "true" ? $".{Pascal(name)}()" : $".{Pascal(name)}({given})",
            _ when tables.Parts.GetValueOrDefault(element)?.Numbers.ContainsKey(name) == true => $".{Pascal(name)}({given})",
            _ when text is not null && tables.Parts.GetValueOrDefault(element)?.Choices().FirstOrDefault(c => c.Name == name) is { } choice => choice.Default == text ? "" : $".{Pascal(name)}(Ui.{element}{Pascal(name)}.{Pascal(text)})",
            _ => throw new NotSupportedException($"{element} takes {name}"),
        };
    }

    // Without a class for one of shadcn's other looks, and an open part by the name its state has: the examples still say it as an older library did.
    private static string Classes(string quoted) => Regex.Replace(quoted, @" ?\bstyle-\w+:\S+?(?=[ ""])", "")
        .Replace("group-data-[state=open]/", "group-data-open/", StringComparison.Ordinal).Replace("group-data-[state=open]:", "group-aria-expanded:", StringComparison.Ordinal).Replace("data-[state=open]:", "aria-expanded:", StringComparison.Ordinal);

    // modifiersClassNames={{ booked: "…" }}: the days so marked are the ones that can't be picked, which the calendar's cells say.
    private static string Marked(ObjectExpression looks) =>
        looks.Properties is [Property { Value: var look }] && Text(look) is { } classes
            ? $".Class({Said(string.Join(' ', Words(classes).Select(static w => w.StartsWith("[&", StringComparison.Ordinal) ? "[&_td[data-disabled]" + w[2..] : "[&_td[data-disabled]]:" + w)))})"
            : throw new NotSupportedException("marks days in several ways");

    private string? Child(Node child, int indent, Dictionary<string, string> scope)
    {
        var mayLack = false;
        // {rows.map((line) => { if (…) { return <A /> } return <B /> })}: one or the other.
        if (child is JsxExpressionContainer { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: var asked }, Arguments: [ArrowFunctionExpression { Params: var takes, Body: BlockStatement { Body: [IfStatement { Test: var test, Consequent: BlockStatement { Body: [ReturnStatement { Argument: JsxElement held }] }, Alternate: null }, ReturnStatement { Argument: JsxElement or_ }] } }] } })
        {
            var names = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [((Identifier)takes[0]).Name] = ((Identifier)takes[0]).Name };
            records.Add(((Identifier)takes[0]).Name);
            if (takes.Count > 1)
            {
                names[((Identifier)takes[1]).Name] = "i";
            }

            var pad = new string(' ', indent + 4);
            return $"{Value(asked, scope)}.Select({(takes.Count > 1 ? $"({((Identifier)takes[0]).Name}, i)" : ((Identifier)takes[0]).Name)} => {Truth(test, names)}\n{pad}? {Markup(held, indent + 4, names)}\n{pad}: {Markup(or_, indent + 4, names)})";
        }

        // {["desktop", "mobile"].map((key) => { const chart = key; return <button /> })}: the names it gives are said where they are read.
        if (child is JsxExpressionContainer { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: var over }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var its }], Body: BlockStatement { Body: var told_ } }] } }
            && told_[^1] is ReturnStatement { Argument: JsxElement each_ } && told_.SkipLast(1).All(static one => one is VariableDeclaration or IfStatement { Test: NonUpdateUnaryExpression { Operator: Operator.LogicalNot }, Consequent: BlockStatement { Body: [ReturnStatement { Argument: NullLiteral }] }, Alternate: null }))
        {
            var names = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [its] = its };
            foreach (var named in told_.OfType<VariableDeclaration>().SelectMany(static v => v.Declarations))
            {
                names[((Identifier)named.Id).Name] = Value(named.Init!, names);
            }

            var rows = over is ArrayExpression ? Listed(over) is { } listed_ && listed_.StartsWith('[') ? "new[] { " + listed_[1..^1] + " }" : throw new NotSupportedException("has a list of more than words") : Value(over, scope);
            return $"{rows}.Select({its} => {Markup(each_, indent, names)})";
        }

        if (child is JsxExpressionContainer { Expression: ChainExpression { Expression: CallExpression reached } })
        {
            child = new JsxExpressionContainer(reached); // item.items?.map(…): a list with nothing in it draws nothing
            mayLack = shapes_ is not null;
        }

        // {cells.map((row, y) => [...row].map((cell, x) => cell === "1" ? <rect … /> : null))}: what stands at a letter of each line, and nothing at the others.
        if (child is JsxExpressionContainer { Expression: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: Identifier { Name: var lined } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var line_ }, Identifier { Name: var down }],
                Body: CallExpression { Callee: MemberExpression { Property: Identifier { Name: "map" }, Object: ArrayExpression { Elements: [SpreadElement { Argument: Identifier { Name: var letters } }] } }, Arguments: [ArrowFunctionExpression { Params: [Identifier { Name: var letter }, Identifier { Name: var along }],
                    Body: ConditionalExpression { Test: BinaryExpression { Operator: Operator.StrictEquality, Left: Identifier { Name: var asked_ }, Right: var mark_ }, Consequent: JsxElement dot, Alternate: NullLiteral } }] } }] } } && letters == line_ && asked_ == letter && Text(mark_) is { Length: 1 } there_)
        {
            var at = new Dictionary<string, string>(scope, StringComparer.Ordinal) { [line_] = line_, [down] = down, [letter] = letter, [along] = along };
            return $"{scope[lined]}.SelectMany(({line_}, {down}) => {line_}.Select(({letter}, {along}) => {letter} == {Letter(there_)} ? {Markup(dot, indent, at)} : null))";
        }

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

                of = list is ArrayExpression ? Listed(list) is { } rows && Indented(rows, indent) is var own ? own.StartsWith('[') ? "new[] { " + own[1..^1] + " }" : own : throw new NotSupportedException("has a list of more than words") : Value(list, scope);
                of = mayLack ? $"({of} ?? [])" : of;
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
                    kinds[((Identifier)given[1]).Name] = "int";
                    item = $"({item}, i)";
                }

                return $"{of}.Select({item} => {Whole(row, indent, inner)})";
            case JsxExpressionContainer { Expression: LogicalExpression { Operator: Operator.LogicalAnd, Left: var when, Right: JsxElementOrFragment shown } }:
                return Whole(shown, indent, scope) is var there && there == Value(when, scope) ? there : $"{Truth(when, scope)} ? {there} : null"; // {item.icon && <item.icon />}
            case JsxExpressionContainer { Expression: ConditionalExpression { Test: var which, Consequent: JsxElement yes, Alternate: JsxElement no } }:
                return $"{Truth(which, scope)} ? {Markup(yes, indent, scope)} : {Markup(no, indent, scope)}";
            case JsxExpressionContainer { Expression: ConditionalExpression { Test: var asks, Consequent: var first, Alternate: var other } } when first is JsxElementOrFragment || other is JsxElementOrFragment:
                return $"{Truth(asks, scope)} ? {Either(first)} : {Either(other)}";
            case JsxExpressionContainer { Expression: var said }:
                var words = Value(said, scope);
                return (said is BinaryExpression and not LogicalExpression) || IsFigure(said) ? $"$\"{{{words}}}\"" : words;
            case JsxElementOrFragment element:
                return Whole(element, indent, scope);
            default:
                throw new NotSupportedException("holds an expression");
        }

        string Either(Node side) => side switch
        {
            JsxFragment { Children: var several } => Inside(several, "", indent, scope, isAlone: true) is var drawn && Literal(drawn.Trim('[', ']', ' ', '\n')) ? drawn.Trim('[', ']', ' ', '\n') : $"(Component)({drawn})",
            JsxElement part => "(Component)" + Markup(part, indent, scope),
            // A range of Rask's has both its ends.
            ConditionalExpression { Test: MemberExpression { Object: Identifier { Name: var range }, Property: Identifier { Name: "to" } }, Consequent: var both } when kinds.GetValueOrDefault(range) == "DateRange?" => Either(both),
            ConditionalExpression { Test: var asks, Consequent: var first, Alternate: var other } => $"{Truth(asks, scope)} ? {Either(first)} : {Either(other)}",
            _ => Value(side, scope),
        };
    }
}
