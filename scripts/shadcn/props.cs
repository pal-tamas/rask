// What a component of a block takes, read from the types shadcn wrote: ({ items }: { items: { title: string, icon?: React.ReactNode }[] }). In C# a property for
// each, and a record for each kind of row, which stands beside the component, for the one that hands the rows over names it too.
using System.Text.RegularExpressions;
using static Jsx;

// One of them: its name in the original, its type here, and whether it may be left out.
internal sealed record Prop(string Name, string Type, bool IsOptional);

// A kind of row: its name here and what it has, in the original's names.
internal sealed record Row(string Name, IReadOnlyList<Prop> Has)
{
    public string Declared => $"public sealed record {Name}({string.Join(", ", Has.OrderBy(static p => p.IsOptional).Select(static p => $"{p.Type}{(p.IsOptional && p.Type != "bool" ? "?" : "")} {Pascal(p.Name)}{(p.IsOptional ? p.Type == "bool" ? " = false" : " = null" : "")}"))});";
}

// A component's: what it takes, the rows among it, and whether it takes whatever else a page says of it (...props).
internal sealed record Shape(IReadOnlyList<Prop> Props, IReadOnlyList<Row> Rows, bool TakesAny)
{
    public static Shape Of(string source, string component, string called)
    {
        var head = Regex.Match(source, $@"function {component}\(\{{(?<takes>[^}}]*)\}}:\s*");
        if (!head.Success)
        {
            return new([], [], false);
        }

        var reader = new Reader(source, head.Index + head.Length, called);
        var props = reader.Props();
        return new([.. props.Where(static p => p.Name != "className")], reader.Rows, head.Groups["takes"].Value.Contains("...", StringComparison.Ordinal));
    }

    /// <summary>With what a page says of it that only its sidebar knows, which it hands on: &lt;AppSidebar side="right" />.</summary>
    public Shape With(IEnumerable<string> passed) => !TakesAny ? this : this with { Props = [.. Props, .. passed.Where(name => !Props.Any(p => p.Name == name)).Select(static name => new Prop(name, "Ui.Sidebar" + Pascal(name), true))] };

    /// <summary>Those of them.</summary>
    public IEnumerable<Prop> Passed => Props.Where(static p => p.Type.StartsWith("Ui.Sidebar", StringComparison.Ordinal));

    private sealed class Reader(string source, int at, string called)
    {
        public List<Row> Rows { get; } = [];

        // { a: string; b?: {…}[] } & React.ComponentProps<typeof SidebarGroup>: what the component names itself.
        public List<Prop> Props()
        {
            var all = new List<Prop>();
            do
            {
                if (Peek('{'))
                {
                    all.AddRange(Members(called));
                }
                else
                {
                    Type(called, ""); // the props of an element
                }
            }
            while (Take('&'));

            return all;
        }

        private List<Prop> Members(string of)
        {
            Take('{');
            var members = new List<Prop>();
            while (!Take('}'))
            {
                var name = Word();
                var isOptional = Take('?');
                if (!Take(':'))
                {
                    throw new NotSupportedException($"has a type that can't be read, at {name}");
                }

                members.Add(new Prop(name, Type(of, name), isOptional));
                _ = Take(';') || Take(',');
            }

            return members;
        }

        private string Type(string of, string name)
        {
            string type;
            if (Peek('{'))
            {
                var one = Pascal(name) is var word && word.EndsWith("ies", StringComparison.Ordinal) ? word[..^3] + "y" : word.EndsWith('s') ? word[..^1] : word;
                var row = of + (of.EndsWith(one, StringComparison.Ordinal) ? name.EndsWith('s') ? "Part" : "Info" : one);
                Rows.Add(new Row(row, Members(row)));
                type = row;
            }
            else
            {
                var word = Word();
                if (Take('<'))
                {
                    for (var deep = 1; deep > 0; at++)
                    {
                        deep += source[at] == '<' ? 1 : source[at] == '>' ? -1 : 0;
                    }
                }

                type = word switch { "string" => "string", "number" => "int", "boolean" => "bool", "React.ReactNode" or "React.ReactElement" => "Component", _ when name.Length == 0 => "", _ => throw new NotSupportedException($"takes a {word}, {name}") };
            }

            while (Take('['))
            {
                Take(']');
                type += "[]";
            }

            return type;
        }

        private bool Peek(char what)
        {
            while (at < source.Length && char.IsWhiteSpace(source[at]))
            {
                at++;
            }

            return at < source.Length && source[at] == what;
        }

        private bool Take(char what)
        {
            if (!Peek(what))
            {
                return false;
            }

            at++;
            return true;
        }

        private string Word()
        {
            Peek(' ');
            var word = Regex.Match(source[at..], @"\A[\w.]+").Value;
            at += word.Length;
            return word.Length > 0 ? word : throw new NotSupportedException("has a type that can't be read");
        }
    }
}
