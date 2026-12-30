// A page of the kit: shadcn's mdx in its order, its examples in C#, and what the parts' own C# says. One text for the site, its search, llms.txt
// and whoever reads the Markdown.
using System.Text;
using System.Text.RegularExpressions;
using static Jsx;

internal sealed class KitPage(string component, string mdx, IReadOnlyList<string> parts, KitCode code, Prose prose, IReadOnlyDictionary<string, string> examples, Func<string, Example> translate, List<string> stops)
{
    // What an app of Rask's has no part in, by its heading: installing, right to left (said by the page's language), the CLI's switches, other frameworks.
    // The Persian calendar is another package of React's; a DateOnly is a day of the Gregorian one.
    private static readonly string[] Left = ["Installation", "RTL", "Cursor", "Changelog", "Next.js", "Upgrade Guide", "Persian / Hijri / Jalali Calendar"];

    private readonly HashSet<string> _steps = [.. parts.SelectMany(p => code.Steps(p)).Select(static s => s.Name)];
    private readonly List<(string Heading, string Text)> _own = [.. parts.SelectMany(p => code.Sections(p))];
    private readonly StringBuilder _page = new();
    private readonly List<string> _drawn = [];

    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public List<string> Blocks { get; } = [];
    public List<string> Missing { get; } = [];

    /// <summary>The blocks of code of the text, each as the class body it compiles in.</summary>
    public List<string> Compiled { get; } = [];

    public int Own { get; private set; }

    public string Write()
    {
        var front = Regex.Match(mdx, @"\A---\n(.*?)\n---\n", RegexOptions.Singleline);
        Title = Regex.Match(front.Value, @"^title: (.*)$", RegexOptions.Multiline).Groups[1].Value;
        Description = prose.Say(component, Regex.Match(front.Value, @"^description: (.*)$", RegexOptions.Multiline).Groups[1].Value, _steps);
        _page.Append($"# {Title}\n\n{Description}\n\n");
        var under = int.MaxValue;
        var used = false;
        foreach (var section in Regex.Split(mdx[front.Length..], @"^(?=##+ )", RegexOptions.Multiline))
        {
            var heading = Regex.Match(section, @"\A(##+) (.*)\n");
            var (depth, name) = (heading.Groups[1].Length, heading.Groups[2].Value.Trim());
            if (heading.Success && depth <= under)
            {
                under = Left.Contains(name) ? depth : int.MaxValue;
            }

            if (heading.Success && depth >= under)
            {
                continue; // and what stands under it
            }

            if (name == "API Reference" || (heading.Success && under == int.MaxValue && InReference(name)))
            {
                continue; // the parts' own C# is the reference; shadcn's sentences about a part stand with it
            }

            var body = Body(section[heading.Length..]);
            var own = heading.Success ? Take(name) : "";
            if (name == "Usage")
            {
                used = true;
                own = string.Join("\n\n", new[] { own, Take("") }.Where(static t => t.Length > 0));
            }

            if (heading.Success && body.Length + own.Length > 0)
            {
                _page.Append($"{heading.Groups[1].Value} {name}\n\n");
            }

            _page.Append(body);
            if (own.Length > 0)
            {
                _page.Append(own).Append("\n\n");
            }
        }

        if (!used && Take("") is { Length: > 0 } rest)
        {
            _page.Append("## Usage\n\n").Append(rest).Append("\n\n");
        }

        // A heading of the comments that shadcn's page has not.
        foreach (var (name, _) in _own.ToList())
        {
            if (Take(name) is { Length: > 0 } text)
            {
                _page.Append($"## {name}\n\n{text}\n\n");
            }
        }

        Reference();
        return _page.ToString().TrimEnd() + "\n";
    }

    // ## API Reference and what stands under it: `### ButtonGroupSeparator` is a part, `### FieldSet` too.
    private bool InReference(string name) => mdx.IndexOf("\n## API Reference", StringComparison.Ordinal) is >= 0 and var at && mdx.IndexOf($"# {name}\n", StringComparison.Ordinal) > at;

    private string Take(string heading)
    {
        var text = string.Join("\n\n", _own.Where(s => s.Heading == heading).Select(static s => s.Text));
        _own.RemoveAll(s => s.Heading == heading);
        Own += text.Length == 0 ? 0 : text.Split("\n\n").Length;
        return text;
    }

    private string Body(string section)
    {
        var body = new StringBuilder();
        foreach (var block in Regex.Split(section, @"\n\s*\n(?=(?:(?:(?!```)[\s\S])*```(?:(?!```)[\s\S])*```)*(?:(?!```)[\s\S])*\z)").Select(static b => b.Trim()).Where(static b => b.Length > 0))
        {
            var preview = Regex.Match(Regex.Replace(block, @"\A<figure[^>]*>\s*|\s*<figcaption.*\z", "", RegexOptions.Singleline), @"\A<ComponentPreview\b[^>]*?\bname=""([\w-]+)""[^>]*/>\z", RegexOptions.Singleline);
            var text = preview.Success ? Preview(preview.Groups[1].Value, Regex.IsMatch(block, @"\btype=""block"""), Regex.Match(block, @"\bpreviewClassName=""([^""]*)""").Groups[1].Value)
                : block.StartsWith("```", StringComparison.Ordinal) ? Code(block)
                : block.StartsWith('|') ? Table(block)
                : prose.Say(component, block, _steps);
            if (text.Length > 0)
            {
                body.Append(text).Append("\n\n");
            }
        }

        return body.ToString();
    }

    // The marker the site draws the example at; its code follows, for whoever reads the Markdown.
    private string Preview(string name, bool isBlock, string room)
    {
        if (!examples.TryGetValue(name, out var shown))
        {
            Missing.Add(name);
            return "";
        }

        if (isBlock)
        {
            Blocks.Add(name); // it fills a window of its own, as on shadcn's site
        }

        _drawn.Add(name);
        // How high shadcn's page makes the box, and how wide what stands in it; the site's own box is at least that.
        var look = string.Join(' ', Words(room).Where(static w => !w.EndsWith("h-auto", StringComparison.Ordinal)).Select(static w => Regex.Replace(w, "(?<=^|:)h-", "min-h-")));
        return $"<!-- {(isBlock ? "block" : "example")}:{name}{(look.Length == 0 ? "" : " " + look)} -->\n\n```csharp\n{shown}\n```";
    }

    private string Code(string block)
    {
        var language = Regex.Match(block, @"\A```(\w*)").Groups[1].Value;
        var text = Regex.Replace(block, @"\A```\w*[^\n]*\n|\n```\z", "");
        if (language is not ("tsx" or "ts" or "jsx"))
        {
            return $"```{language}\n{text}\n```";
        }

        if (Regex.Replace(text, @"^import (?:[^;`]*?) from ""[^""]*""|^import ""[^""]*""|^""use client""", "", RegexOptions.Multiline).Trim().Length == 0)
        {
            return ""; // nothing to import: Ui is there
        }

        try
        {
            var made = translate(text);
            Compiled.Add(made.Class);
            return $"```csharp\n{made.Shown}\n```";
        }
        catch (NotSupportedException why)
        {
            prose.Leave(component, "a block of code that " + why.Message, text.ReplaceLineEndings(" "));
            return "";
        }
    }

    // A table of props is what the reference is made of; any other is as it is written.
    private string Table(string block)
    {
        if (Regex.IsMatch(block.Split('\n')[0], @"\|\s*(?:Prop|Property|Name)\s*\|"))
        {
            prose.Leave(component, "a table of React's props: the reference is made of the C# members", block.Split('\n')[0]);
            return "";
        }

        return string.Join('\n', block.Split('\n').Select(row => prose.Say(component, row, _steps)));
    }

    private void Reference()
    {
        var own = parts.Where(code.Has).ToList();
        if (own.Count == 0)
        {
            return;
        }

        _page.Append("## API Reference\n\n").Append(code.Sections("Part").Select(static s => s.Text).FirstOrDefault() ?? "").Append("\n\n");
        foreach (var part in own)
        {
            // What shadcn's page says of the part, then what its comment does.
            var said = Regex.Match(mdx, $@"^###? {part}\n(.*?)(?=^#|\z)", RegexOptions.Multiline | RegexOptions.Singleline) is { Success: true } section && InReference(part) ? Body(section.Groups[1].Value) : "";
            var steps = code.Steps(part);
            _page.Append($"### {part}\n\n{code.Summary(part)}\n\n{said}");
            Own += 1 + steps.Count;
            if (steps.Count > 0)
            {
                _page.Append("| Step | Takes | |\n|---|---|---|\n").Append(string.Concat(steps.Select(static s => $"| `.{s.Name}` | {s.Takes.Replace("|", "\\|", StringComparison.Ordinal)} | {s.About.Replace("|", "\\|", StringComparison.Ordinal)} |\n"))).Append('\n');
            }
        }

        if (_own.Count > 0)
        {
            stops.Add($"{component}: the comments have a heading twice, {_own[0].Heading}.");
        }
    }
}
