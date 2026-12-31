// shadcn's sentences, said for C#. A sentence is taken over as it is, said by a rule that holds for every component, or left out by a rule that
// names what it is about. There is no list of sentences: one that no rule knows stops the run. What a reader lacks where one is left out stands
// in the /// comment of the part, under the same heading.
using System.Text.RegularExpressions;
using static Jsx;

internal sealed class Prose(HashSet<string> documented, List<string> stops)
{
    // What a sentence is about when it says nothing to whoever writes C#. The first that matches names it.
    private static readonly (string About, Regex When)[] LeftOut =
    [
        ("a picture of shadcn's site", new(@"\A<Image\b")),
        ("the file shadcn's CLI copies into an app: Rask's parts come in a package", new(@"\.tsx\b|`SIDEBAR_\w+`|components\.json|npx |shadcn@latest")),
        ("a hook of React's", new(@"`?\buse[A-Z]\w+")),
        ("time zones and hydration: a day in Rask is a DateOnly", new(@"[Tt]ime ?[Zz]one|[Hh]ydrat")),
        ("drawing one element as another: in Rask an address makes a link, and a trigger holds its button", new(@"`render`|`buttonVariants`|nativeButton|custom link component")),
        ("the space around an icon or a spinner: in Rask its place among the children says it", new(@"`?data-icon")),
        ("what a control and its field are marked with: in Rask the form marks them", new(@"`(?:aria|data)-(?:invalid|disabled)`")),
        ("state kept in a pair of props: in Rask a member is bound", new(@"`on(?:Open|Value|Checked|Selected|Month)?Change`|`onSelect`|`errors`|react-hook-form")),
        ("the documentation of the library under shadcn's component", new(@"\]\(https?://(?:base-ui\.com|react-day-picker|daypicker|tanstack|(?:www\.)?npmjs|github\.com|input-otp|cmdk|ui\.shadcn)|chrono-node|cmdk|@tanstack|DayPicker|recharts|date-fns")),
        ("a page of shadcn's about React's form libraries or its other sites", new(@"\]\(/docs/(?:forms|ai-elements|rtl|dark-mode|installation|changelog)")),
        ("props handed on to Base UI", new(@"passed through|accepts all|Base UI")),
        ("what a toast is, said in an object: in Rask it is the method that says it, Toast.Success, and the steps after it", new(@"`actionProps`|`type` option|`success`, `info`")),
        ("a slot shadcn's CSS looks for", new(@"`data-slot=")),
    ];

    // The names of C# that go by another word than the prop's.
    private static readonly Dictionary<string, string> Called = new(StringComparer.Ordinal) { ["className"] = "Class", ["defaultOpen"] = "Open", ["defaultValue"] = "Value", ["captionLayout"] = "Dropdown" };

    public int AsItIs { get; private set; }
    public int ByRule { get; private set; }
    public List<(string Page, string About, string Sentence)> Left { get; } = [];

    // What is left of a paragraph or a list; empty when nothing is. `steps`: the steps the page's parts have.
    public string Say(string page, string block, IReadOnlySet<string> steps)
    {
        var bare = Regex.Replace(block, @"</?Callout[^>]*>|<Kbd>|</Kbd>", "").Trim();
        if (bare.StartsWith("<Image", StringComparison.Ordinal))
        {
            Left.Add((page, LeftOut[0].About, Regex.Match(bare, @"alt=""([^""]*)""").Groups[1].Value));
            return "";
        }

        bare = Regex.Replace(bare, @"\n[ \t]+(?=\w)", " ");
        return bare.StartsWith("- ", StringComparison.Ordinal)
            ? string.Join('\n', Regex.Split(bare, @"\n(?=- )").Select(item => Sentences(page, item[2..], steps)).Where(static item => item.Length > 0).Select(static item => "- " + item))
            : Sentences(page, bare, steps);
    }

    public void Leave(string page, string about, string what) => Left.Add((page, about, what));

    private string Sentences(string page, string text, IReadOnlySet<string> steps) =>
        string.Join(' ', Regex.Split(text, @"(?<=[a-z0-9)`*][.!?](?:\*\*)?)\s+(?=[A-Z`*\[])").Select(sentence => One(page, sentence.Trim(), steps)).Where(static s => s.Length > 0));

    private string One(string page, string sentence, IReadOnlySet<string> steps)
    {
        if (LeftOut.FirstOrDefault(rule => rule.When.IsMatch(sentence)) is { About: { } about })
        {
            Left.Add((page, about, sentence));
            return "";
        }

        // A link goes to our page, or is its words; <Spinner /> is Spinner; variant="outline" is .Outline; `size` is .Size where a part has it.
        var plain = Regex.Replace(sentence, @"\[([^\]]+)\]\(/docs/components/(?:base/|radix/)?([\w-]+)\)", m => documented.Contains(m.Groups[2].Value) ? $"[{m.Groups[1].Value}]({m.Groups[2].Value}.md)" : m.Groups[1].Value);
        plain = Regex.Replace(plain, @" for React(?=\.)", "");
        plain = Regex.Replace(plain, @"`toast\.(\w+)`", static m => $"`Toast.{Pascal(m.Groups[1].Value)}`");
        plain = Regex.Replace(plain, @"`<([A-Z]\w+)(?: ?/)?>`", "`$1`");
        plain = Regex.Replace(plain, @"(?:the )?`type=""(\w+)""`(?: prop)?", static m => $"`.Type(InputType.{Pascal(m.Groups[1].Value)})`");
        plain = Regex.Replace(plain, @"(?:the )?`mode=""\w+""`(?: prop)?", "@@");
        plain = Regex.Replace(plain, @"(?:the )?`captionLayout=""dropdown""`(?: prop)?", "`.Dropdown()`");
        plain = Regex.Replace(plain, @"(?:the )?`(?:variant|size|orientation|align|side)=""([\w-]+)""`(?: prop)?", static m => $"`.{Pascal(m.Groups[1].Value)}`");
        plain = Regex.Replace(plain, @"(?:the )?`(\w+)=\{([^}]*)\}`(?: prop)?", m => Step(m.Groups[1].Value, steps) is { } step ? $"`.{step}({m.Groups[2].Value})`" : "@@");
        plain = Regex.Replace(plain, @"(?:[Tt]he )?`(\w+)`(?= props?\b)( props?)", m => Step(m.Groups[1].Value, steps) is { } step ? $"`.{step}`" : "@@");
        plain = Regex.Replace(plain, @"`className=""([^""]*)""`", @"`.Class(""$1"")`");
        plain = Regex.Replace(plain, @"\b([a-z]+(?:[A-Z][a-z]+)*) and ([a-z]+(?:[A-Z][a-z]+)*) props\b", m => (Step(m.Groups[1].Value, steps), Step(m.Groups[2].Value, steps)) is ({ } one, { } two) ? $"`.{one}` and `.{two}`" : "@@");
        if (plain.Contains("@@", StringComparison.Ordinal))
        {
            Left.Add((page, "a prop no step of Rask's stands for", sentence));
            return "";
        }

        if (Regex.IsMatch(plain, @"<[A-Z]|`[^`.][^`]*[<{][^`]*`|\bprops?\b|\bReact\b|react-|className|/docs/"))
        {
            stops.Add($"no rule of prose.cs knows this sentence of {page}: {sentence}");
        }

        if (plain == sentence)
        {
            AsItIs++;
        }
        else
        {
            ByRule++;
        }

        return plain;
    }

    private static string? Step(string prop, IReadOnlySet<string> steps) => (Called.GetValueOrDefault(prop) ?? Pascal(prop)) is var step && (step == "Class" || steps.Contains(step)) ? step : null;
}
