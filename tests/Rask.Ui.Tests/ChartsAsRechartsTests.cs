using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Rask.Site.Kit;
using Rask.Testing;

namespace UiTests;

/// <summary>
///     Every chart of shadcn's registry, as the documentation shows it, is drawn mark by mark where recharts draws it. What recharts drew
///     is in <c>scripts/shadcn/recharts</c>, a file for each (<c>scripts/shadcn/recharts.cs</c> asks it anew).
/// </summary>
public sealed partial class ChartsAsRechartsTests : ComponentTest
{
    private static readonly string Answers = Path.Combine(Root(), "scripts/shadcn/recharts");

    public static TheoryData<string> Charts => [.. Directory.EnumerateFiles(Answers, "*.svg").Select(static file => Path.GetFileNameWithoutExtension(file)).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Charts))]
    public void A_chart_has_the_marks_recharts_draws(string chart)
    {
        var theirs = Marks(File.ReadAllText(Path.Combine(Answers, chart + ".svg"))).ToList();
        var ours = Marks(Drawn(InEnglish(() => Render(KitExampleOf.Name(chart)).Html))).ToList();

        var missing = theirs.Where(mark => !Taken(ours, mark)).ToList();
        Assert.True(missing.Count == 0 && ours.Count == 0, $"{chart}: recharts has\n  {string.Join("\n  ", missing)}\nand Rask\n  {string.Join("\n  ", ours)}");
    }

    // The words and numbers of an axis are written in the reader's culture; shadcn's page is an American's.
    private static string InEnglish(Func<string> draw)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            return draw();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static string Root()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "Rask.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    // The chart's own <svg>: one a page puts in it, an icon, stands inside.
    private static string Drawn(string html)
    {
        var from = html.LastIndexOf("<svg", html.IndexOf("recharts-surface", StringComparison.Ordinal), StringComparison.Ordinal);
        var depth = 0;
        foreach (Match tag in SvgTag().Matches(html, from))
        {
            depth += tag.Value[1] == '/' ? -1 : 1;
            if (depth == 0)
            {
                return html[from..tag.Index];
            }
        }

        return html[from..];
    }

    // Each mark as its tag, its colours and its numbers. What draws nothing, and what only a clip is made of, is left out.
    private static IEnumerable<string> Marks(string svg)
    {
        foreach (Match mark in Mark().Matches(Unseen().Replace(svg, "")))
        {
            var said = Attribute().Matches(mark.Groups["said"].Value).ToDictionary(static a => a.Groups["name"].Value, static a => WebUtility.HtmlDecode(a.Groups["value"].Value), StringComparer.Ordinal);
            if (said.GetValueOrDefault("visibility") == "hidden" || said.GetValueOrDefault("d") == "")
            {
                continue;
            }

            // How far recharts' line has come in as it draws itself, which is no dash.
            if (said.GetValueOrDefault("stroke-dasharray") == "0px 0px")
            {
                said.Remove("stroke-dasharray");
            }

            string[] names = mark.Groups["tag"].Value switch
            {
                "line" => ["x1", "y1", "x2", "y2", "stroke"],
                "circle" => ["cx", "cy", "r", "fill", "stroke", "fill-opacity"],
                "rect" => ["x", "y", "width", "height", "fill", "stroke"],
                "text" => ["fill", "text-anchor", "transform", "font-size"],
                "tspan" => ["x", "y", "dy"],
                _ => ["d", "fill", "stroke", "fill-opacity", "stroke-width", "stroke-dasharray"],
            };
            yield return $"{mark.Groups["tag"].Value} {string.Join(' ', names.Where(said.ContainsKey).Select(name => $"{name}={Spaces().Replace(said[name], "")}"))} {WebUtility.HtmlDecode(mark.Groups["words"].Value).Trim()}".TrimEnd();
        }
    }

    private static bool Taken(List<string> marks, string mark)
    {
        var at = marks.FindIndex(other => IsSame(mark, other));
        if (at >= 0)
        {
            marks.RemoveAt(at);
        }

        return at >= 0;
    }

    // The same words around the same numbers, to a fiftieth of a pixel.
    private static bool IsSame(string one, string other)
    {
        var (a, b) = (Number().Matches(one), Number().Matches(other));
        return a.Count == b.Count && Number().Replace(one, "#") == Number().Replace(other, "#")
            && a.Zip(b).All(static pair => Math.Abs(double.Parse(pair.First.Value, CultureInfo.InvariantCulture) - double.Parse(pair.Second.Value, CultureInfo.InvariantCulture)) < 0.02);
    }

    [GeneratedRegex("</?svg\\b", RegexOptions.None, 5000)]
    private static partial Regex SvgTag();

    [GeneratedRegex("<(?<tag>path|line|circle|rect|text|tspan)\\b(?<said>[^>]*)>(?<words>[^<]*)", RegexOptions.ExplicitCapture, 5000)]
    private static partial Regex Mark();

    [GeneratedRegex("(?<name>[\\w-]+)=\"(?<value>[^\"]*)\"", RegexOptions.ExplicitCapture, 5000)]
    private static partial Regex Attribute();

    [GeneratedRegex("<clipPath[\\s\\S]*?</clipPath>|<path[^>]*recharts-polar-angle-axis-line[^>]*>|<line[^>]*recharts-polar-angle-axis-tick-line[^>]*>", RegexOptions.None, 5000)]
    private static partial Regex Unseen();

    [GeneratedRegex("(?<=[A-Za-z,])\\s+|\\s+(?=[A-Za-z])", RegexOptions.None, 5000)]
    private static partial Regex Spaces();

    [GeneratedRegex("-?\\d+(\\.\\d+)?(e-?\\d+)?", RegexOptions.ExplicitCapture, 5000)]
    private static partial Regex Number();
}
