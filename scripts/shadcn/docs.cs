// The comments the kit's parts carry: shadcn's mdx in its order and its words, as the /// of the C# it is about. The component's own class has the page:
// shadcn's sentence as its summary, its sections as remarks, its examples by name (their code stands in their classes). A part has what shadcn says of
// it. The pages, the search, llms.txt and the IDE's help are made of these (scripts/docs/pages.cs), and of nothing else.
using System.Text;
using System.Text.RegularExpressions;
using static Jsx;

internal sealed class KitComment(string component, string mdx, IReadOnlyList<string> parts, PartsCode code, Prose prose, IReadOnlySet<string> examples, Func<string, Example> translate, Func<string, string[]?> byHand)
{
    private const int Width = 150;

    // What an app of Rask's has no part in, by its heading: installing, right to left (said by the page's language), the CLI's switches, other frameworks.
    // The Persian calendar is another package of React's; a DateOnly is a day of the Gregorian one.
    private static readonly string[] Left = ["Installation", "RTL", "Cursor", "Changelog", "Next.js", "Upgrade Guide", "Updating to Recharts v3", "Migrating from Vaul", "Persian / Hijri / Jalali Calendar", "Base Colors", "Without CSS Variables", "Project Structure", "Set up Table Features", "Pagination is already enabled"];

    // What a search result says after shadcn's own sentence, the longest that fits.
    private static readonly string[] Endings =
    [
        " shadcn/ui's {0} as a C# component for ASP.NET Core and WebAssembly, with live examples and every step.",
        " shadcn/ui's {0} in C# for ASP.NET Core and WebAssembly, with live examples.",
        " In C#, with live examples of each use and every step it takes.",
        " In C#, with live examples.",
        "",
    ];

    private static readonly string[] GuideEndings = [" shadcn/ui's {0} guide for C# apps on ASP.NET Core and WebAssembly, drawn with Rask.Ui.", " shadcn/ui's {0} guide for C# apps, drawn with Rask.Ui."];

    // Of a page that is many of one thing: Area Charts.
    private static readonly string[] ManyEndings = [" shadcn/ui's {0} in C# for ASP.NET Core and WebAssembly, live and with their code.", " shadcn/ui's {0} in C#, live and with their code.", " In C#, with their code.", ""];

    private readonly HashSet<string> _steps = [.. parts.SelectMany(p => code.Steps(p, [])).Select(static s => s.Name)];

    // The headings the halves by hand have something under: one shadcn's page has and says nothing for Rask under is written for them.
    private readonly HashSet<string> _own = [.. parts.SelectMany(p => code.Sections("Ui" + p)).SelectMany(static c => c).Where(static s => s.Blocks.Count > 0).Select(static s => s.Heading)];

    public string Address { get; } = "https://rask.sh/docs/components/" + component + "/";

    public List<string> Missing { get; } = [];

    /// <summary>The comment of the page, and by its part what shadcn says of each.</summary>
    /// <param name="page">The part the page stands on; null for a recipe or a guide, which has none.</param>
    /// <param name="itself">What the part is, where no half by hand says it.</param>
    /// <param name="group">Where the kit's menu has a page that is no component's.</param>
    public (string Page, Dictionary<string, string> Parts) Write(string? page, string? itself, string? group)
    {
        var front = Regex.Match(mdx, @"\A---\n(.*?)\n---\n", RegexOptions.Singleline);
        var title = Regex.Match(front.Value, @"^title: (.*)$", RegexOptions.Multiline).Groups[1].Value;
        var description = prose.Say(component, Regex.Match(front.Value, @"^description: (.*)$", RegexOptions.Multiline).Groups[1].Value, _steps);
        var remarks = new StringBuilder();
        var under = int.MaxValue;
        var over = "";
        foreach (var section in Regex.Split(mdx[front.Length..], @"^(?=##+ )", RegexOptions.Multiline))
        {
            var heading = Regex.Match(section, @"\A(##+) (.*)\n");
            var (depth, name) = (heading.Groups[1].Length, Regex.Replace(heading.Groups[2].Value.Trim(), @"`<(\w+)(?: /)?>`", "$1"));
            if (heading.Success && depth <= under)
            {
                under = Left.Contains(name) ? depth : int.MaxValue;
            }

            if (heading.Success && (depth >= under || name == "API Reference" || InReference(name)))
            {
                continue; // what shadcn says of a part stands with the part
            }

            var body = Body(section[heading.Length..], Slug(name));
            if (heading.Success && depth == 2)
            {
                over = "";
            }

            if (heading.Success && (body.Length > 0 || _own.Contains(name)))
            {
                remarks.Append(over);
                over = "";
                remarks.Append(Line(depth == 2 ? $"<para><b>{Xml(name)}</b></para>" : $"<para><b><i>{Xml(name)}</i></b></para>"));
            }

            else if (heading.Success && depth == 2)
            {
                over = Line($"<para><b>{Xml(name)}</b></para>"); // written with the first of its parts that has something to say
            }

            remarks.Append(body);
        }

        var about = parts.Where(p => code.Has("Ui" + p)).ToDictionary(static p => p, OfPart, StringComparer.Ordinal);
        if (page is not null && (itself is not null || about[page].Length > 0))
        {
            remarks.Append(Line("<para><b>API Reference</b></para>")).Append(itself is null ? "" : Line($"<para>{itself}</para>")).Append(about[page]);
        }

        var said = (group switch { null => Endings, "Charts" => ManyEndings, _ => GuideEndings }).Select(ending => string.Format(System.Globalization.CultureInfo.InvariantCulture, ending, title)).First(ending => description.Length + ending.Length <= 160);
        var named = page is null ? "" : $" parts=\"{string.Join(' ', about.Keys)}\" shares=\"UiBlock\"";
        return ($"/// <summary>{Inline(description)}</summary>\n{Remarks(remarks.ToString())}/// <page address=\"/docs/components/{component}\" title=\"{Xml(title)}\"{named}{(group is null ? "" : $" group=\"{group}\"")} search=\"{Xml(title)}{(group is null ? " component" : "")} in C#, from shadcn/ui\"\n///     description=\"{Xml(description + said).Replace("\"", "&quot;", StringComparison.Ordinal)}\" />\n",
            about.Where(p => p.Key != page && p.Value.Length > 0).ToDictionary(static p => p.Key, static p => Remarks(p.Value), StringComparer.Ordinal));
    }

    public static string Remarks(string lines) => lines.Length == 0 ? "" : $"/// <remarks>\n{lines}/// </remarks>\n";

    private string OfPart(string part) =>
        Regex.Match(mdx, $@"^###? {part}\n(.*?)(?=^#|\z)", RegexOptions.Multiline | RegexOptions.Singleline) is { Success: true } section && InReference(part) ? Body(section.Groups[1].Value, "api-reference") : "";

    // ## API Reference and what stands under it: `### ButtonGroupSeparator` is a part, `### FieldSet` too.
    private bool InReference(string name) => mdx.IndexOf("\n## API Reference", StringComparison.Ordinal) is >= 0 and var at && mdx.IndexOf($"# {name}\n", StringComparison.Ordinal) > at;

    private string Body(string section, string at)
    {
        var body = new StringBuilder();
        foreach (var block in Regex.Split(section, @"\n\s*\n(?=(?:(?:(?!```)[\s\S])*```(?:(?!```)[\s\S])*```)*(?:(?!```)[\s\S])*\z)").Select(static b => b.Trim()).Where(static b => b.Length > 0))
        {
            var preview = Regex.Match(Regex.Replace(block, @"\A<figure[^>]*>\s*|\s*<figcaption.*\z", "", RegexOptions.Singleline), @"\A<ComponentPreview\b(?:[^>""]|""[^""]*"")*?\bname=""([\w-]+)""(?:[^>""]|""[^""]*"")*/>\z", RegexOptions.Singleline);
            body.Append(preview.Success ? Preview(preview.Groups[1].Value, Regex.IsMatch(block, @"\btype=""block"""), Regex.Match(block, @"\bpreviewClassName=""([^""]*)""").Groups[1].Value + Regex.Match(block, @"\bclassName=""[^""]*\[&_\.preview>div\](:w-full)").Groups[1].Value.Replace(":", " *:", StringComparison.Ordinal), at)
                : block.StartsWith("```", StringComparison.Ordinal) ? Code(block)
                : Regex.IsMatch(block, @"\A<ComponentSource\b") ? byHand(block) is { } sources ? Shows(sources) : throw new NotSupportedException($"{component} shows a file, and written.json has no line for it: {block.ReplaceLineEndings(" ")}")
                : block.StartsWith('|') ? Table(block)
                : block.StartsWith("<Step>", StringComparison.Ordinal) ? Step(prose.Say(component, block, _steps))
                : Text(prose.Say(component, block, _steps)));
        }

        return body.ToString();
    }

    // An example by its class, and where it runs, for whoever reads this in an IDE.
    private string Preview(string name, bool isBlock, string room, string at)
    {
        if (name.EndsWith("-rtl", StringComparison.Ordinal))
        {
            return ""; // the same example in Arabic: left out on every page
        }

        if (!examples.Contains(name))
        {
            Missing.Add(name);
            return "";
        }

        // How high shadcn's page makes the box, and how wide what stands in it; the site's own box is at least that.
        var look = string.Join(' ', Words(room).Where(static w => !w.EndsWith("h-auto", StringComparison.Ordinal)).Select(static w => Regex.Replace(w, "(?<=^|:)h-", "min-h-")));
        return Line($"<code source=\"{Pascal(name)}Example.cs\"{(look.Length == 0 ? "" : $" room=\"{Xml(look)}\"")}{(isBlock ? " window=\"true\"" : "")}>{Address}{(at.Length == 0 ? "" : "#" + at)}</code>");
    }

    private string Code(string block)
    {
        var language = Regex.Match(block, @"\A```(\w*)").Groups[1].Value;
        var text = Regex.Replace(block, @"\A```\w*[^\n]*\n|\n```\z", "");
        if (block.Contains("components.json", StringComparison.Ordinal))
        {
            prose.Leave(component, "the settings of shadcn's CLI", text.ReplaceLineEndings(" "));
            return "";
        }

        if (language is "css" && text.IndexOf(":root {", StringComparison.Ordinal) is > 0 and var own && text.StartsWith("@import \"tailwindcss\"", StringComparison.Ordinal))
        {
            // What stands before the variables is the kit's own import, and what stands after them its rules for the page.
            text = text[own..(text.IndexOf("\n}\n", text.IndexOf(".dark {", own, StringComparison.Ordinal), StringComparison.Ordinal) + 2)];
        }

        if (language is not ("tsx" or "ts" or "jsx"))
        {
            return Fenced($"<code lang=\"{language}\">", text);
        }

        if (Regex.Replace(text, @"^import (?:[^;`]*?) from ""[^""]*""|^import ""[^""]*""|^""use client""", "", RegexOptions.Multiline).Trim().Length == 0)
        {
            return ""; // nothing to import: Ui is there
        }

        if (byHand(text) is { } written)
        {
            return Shows(written);
        }

        try
        {
            return Fenced("<code>", translate(text).Shown);
        }
        catch (NotSupportedException why)
        {
            prose.Leave(component, "a block of code that " + why.Message, text.ReplaceLineEndings(" "));
            return "";
        }

        static string Fenced(string open, string code) => $"///     {open}<![CDATA[\n" + string.Concat(code.Split('\n').Select(static l => l.Length == 0 ? "///\n" : "/// " + l + "\n")) + Line("]]></code>");
    }

    // Code of the site's kit in place of shadcn's: a file, or what an example returns.
    private string Shows(string[] sources) => string.Concat(sources.Select(source => Line($"<code source=\"{source}\"{(source.EndsWith("Example.cs", StringComparison.Ordinal) ? " live=\"false\"" : "")}>{Address}</code>")));

    // A table of props is what the reference is made of; any other is as it is written.
    private string Table(string block)
    {
        var rows = block.Split('\n').Select(static r => r.Trim().Trim('|').Split('|').Select(static c => c.Trim()).ToList()).ToList();
        if (rows[0][0] is "Prop" or "Property" or "Name")
        {
            prose.Leave(component, "a table of React's props: the reference is made of the C# members", block.Split('\n')[0]);
            return "";
        }

        // A comment's table has two columns: what stands in more follows in the second, under its head.
        rows = [.. rows.Select((row, at) => new List<string> { row[0], row[1] + (at < 2 ? "" : string.Concat(row.Skip(2).Select((cell, i) => $" {rows[0][i + 2]}: {cell}"))) })];
        return Line("<list type=\"table\">") + Row("listheader", rows[0]) + string.Concat(rows.Skip(2).Select(r => Row("item", r))) + Line("</list>");

        string Row(string element, List<string> cells) => Line($"    <{element}><term>{Inline(prose.Say(component, cells[0], _steps))}</term><description>{Inline(prose.Say(component, cells[1], _steps))}</description></{element}>");
    }

    // A step of a guide heads what it says to do.
    private static string Step(string said) => said.Length == 0 ? "" : Line($"<para><b><i>{Xml(said.Replace("`", "", StringComparison.Ordinal).TrimEnd('.', ':'))}</i></b></para>");

    // A paragraph, or a list.
    private static string Text(string said) => said.Length == 0 ? ""
        : !said.StartsWith("- ", StringComparison.Ordinal) ? Line($"<para>{Inline(Regex.Replace(said, @"\A\*\*([^*]+)\*\*\z", "$1"))}</para>") // a paragraph all in bold would be a heading
        : Line("<list type=\"bullet\">") + string.Concat(said.Split('\n').Select(static item => Line($"    <item><description>{Inline(item[2..])}</description></item>"))) + Line("</list>");

    // Markdown's marks as a comment's: `code`, **bold**, [a link](button.md).
    private static string Inline(string text) => string.Concat(Regex.Split(text, "(`[^`]*`)").Select(static piece => piece is ['`', .., '`']
        ? $"<c>{Xml(piece[1..^1])}</c>"
        : Regex.Replace(Xml(piece), @"\[([^\]]+)\]\(([^)]+)\)", static m => $"<see href=\"{Regex.Replace(m.Groups[2].Value, @"^([\w-]+)\.md$", "https://rask.sh/docs/components/$1/")}\">{m.Groups[1].Value}</see>"))) is var marked
        ? Regex.Replace(marked, @"\*\*(.+?)\*\*", "<b>$1</b>")
        : "";

    private static string Xml(string text) => text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static string Slug(string heading) => Regex.Replace(heading.ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-');

    // Lines of a comment, broken where a space stands outside a tag.
    private static string Line(string text)
    {
        var lines = new StringBuilder();
        var margin = "///     " + text[..^text.TrimStart().Length];
        var line = margin;
        foreach (var word in Regex.Matches(text.TrimStart(), @"(?:<[^>]*>|[^<\s])+").Select(static m => m.Value))
        {
            if (line.Length > margin.Length && line.Length + word.Length >= Width)
            {
                lines.Append(line.TrimEnd()).Append('\n');
                line = margin;
            }

            line += word + " ";
        }

        return lines.Append(line.TrimEnd()).Append('\n').ToString();
    }
}
