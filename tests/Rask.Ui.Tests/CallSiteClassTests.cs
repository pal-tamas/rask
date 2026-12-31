using System.Text.RegularExpressions;

namespace UiTests;

/// <summary>A class written where a part is used stands to the part's own look as in shadcn: held over every rule of the kit's sheets and every class its code writes.</summary>
public sealed partial class CallSiteClassTests
{
    private static readonly string[] Sheets =
        ["kit.css", "parts.css", "nova.css", "vega.css", "generated/theme.css", "generated/nova.css", "generated/vega.css"];

    // What stands outside every layer and draws nothing by itself: names, imports, settings, and utilities, which are the app's own to write.
    private static readonly string[] DrawNothing = ["@import", "@custom-variant", "@theme", "@utility", "@property"];

    // shadcn's own: its shimmer, a class only an app writes, stands still for who asked for less motion.
    private const string LessMotion = "@media (prefers-reduced-motion: reduce)";

    [Fact]
    public void What_always_holds_stands_below_the_utilities_and_what_holds_in_a_state_among_them()
    {
        var blocks = Sheets.SelectMany(static sheet => OutermostOf(Sheet(sheet)).Select(block => (sheet, block))).ToArray();

        var above = blocks.Where(static b => !DrawNothing.Any(word => b.block.StartsWith(word, StringComparison.Ordinal))
                                             && b.block is not ("@layer components" or "@layer base" or "@layer theme" or LessMotion)
                                             && !(b.block is "@layer utilities" && b.sheet.StartsWith("generated/", StringComparison.Ordinal))).ToArray();

        Assert.True(blocks.Length > 60, $"{blocks.Length} blocks were read.");
        Assert.True(above.Length == 0, "These win over a class at the call site: " + string.Join(" | ", above.Select(static b => b.sheet + ": " + b.block)));
    }

    [Fact]
    public void No_rule_written_by_hand_is_important()
    {
        // The generated ones are important where shadcn's are.
        string[] byHand = ["kit.css", "parts.css"];

        var important = byHand.Where(static sheet => Important().IsMatch(Sheet(sheet))).ToArray();

        Assert.True(important.Length == 0, "!important wins over a class at the call site: " + string.Join(", ", important));
    }

    [Fact]
    public void Every_class_the_kit_writes_is_styled_by_the_kit()
    {
        var styled = Sheets.SelectMany(static sheet => Styled().Matches(Sheet(sheet)).Select(static m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        var written = Directory.EnumerateFiles(Path.Combine(Root(), "src/Rask.Ui"), "*.cs", SearchOption.AllDirectories)
            .Where(static file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !file.EndsWith("UiLook.g.cs", StringComparison.Ordinal))
            .SelectMany(static file => ClassesOf(Remark().Replace(File.ReadAllText(file), "")).Select(name => (file: Path.GetFileName(file), name))).ToArray();

        // An app's Tailwind reads the app's files: a utility written here is styled only while the app happens to write the same one.
        // `group/field` styles nothing: it is a name the classes of what is inside look for. So is `ui-size-own`, for the button around an icon.
        var lost = written.Where(w => !styled.Contains(w.name) && !w.name.StartsWith("group/", StringComparison.Ordinal) && !w.name.StartsWith("peer/", StringComparison.Ordinal) && w.name is not ("ui-size-own" or "group" or "peer")).Select(static w => w.file + ": " + w.name).Distinct().ToArray();

        Assert.True(written.Length > 20, $"{written.Length} classes were read.");
        Assert.True(lost.Length == 0, "In no sheet of the kit: " + string.Join(", ", lost));
    }

    // The words in quotes inside every .Class(…), its brackets counted.
    private static IEnumerable<string> ClassesOf(string code)
    {
        foreach (Match call in ClassCall().Matches(code))
        {
            var from = call.Index + call.Length;
            var depth = 1;
            var at = from;
            for (; at < code.Length && depth > 0; at++)
            {
                depth += code[at] switch { '(' => 1, ')' => -1, _ => 0 };
            }

            foreach (Match text in Quoted().Matches(code[from..at]))
            {
                foreach (var name in text.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    yield return name;
                }
            }
        }
    }

    // What each outermost block or statement of a sheet opens with.
    private static IEnumerable<string> OutermostOf(string css)
    {
        var depth = 0;
        var from = 0;
        for (var i = 0; i < css.Length; i++)
        {
            if (css[i] == '{' && depth++ == 0 || css[i] == ';' && depth == 0)
            {
                yield return css[from..i].Trim();
            }

            if (css[i] == '}')
            {
                depth--;
            }

            if (depth == 0 && css[i] is '}' or ';')
            {
                from = i + 1;
            }
        }
    }

    private static string Sheet(string name) => Comment().Replace(File.ReadAllText(Path.Combine(Root(), "src/Rask.Ui/Styles", name)), "");

    private static string Root()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Rask.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    [GeneratedRegex(@"\.Class\(")]
    private static partial Regex ClassCall();

    [GeneratedRegex(@"^\s*//.*$", RegexOptions.Multiline)]
    private static partial Regex Remark();

    [GeneratedRegex("\"([^\"]*)\"")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\.(ui-[a-z][\w-]*)")]
    private static partial Regex Styled();

    [GeneratedRegex(@"!\s*important|@apply[^;]*(\s!|:!|\w!)")]
    private static partial Regex Important();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();
}
