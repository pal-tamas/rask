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
        ("the file shadcn's CLI copies into an app: Rask's parts come in a package", new(@"\.tsx\b|`SIDEBAR_\w+`|components\.json|`tailwind\.\w+`|npx |shadcn@latest")),
        ("the library that colours shadcn's code: what does it in C# is shown under the same heading", new(@"[Ss]hiki|`highlightCode`|\bthe hook\b|React skips them|\AEach language loads|\AThe list ships with")),
        ("a library of React's that reads Markdown", new(@"[Ss]treamdown|useIsCodeFenceIncomplete")),
        ("shadcn's part without its look, a package for React", new(@"\]\(/docs/react/|@shadcn/react")),
        ("how React draws a page again", new(@"React (?:state|rerenders)")),
        ("recharts, the library of React's under shadcn's charts, and its versions: in Rask the parts of its names are Rask's own", new(@"\bRecharts\b|locked into|components are yours|`ChartTooltip\.defaultIndex`|instead of `hsl\(|already defines it")),
        ("code to copy: Rask's parts come in a package", new(@"[Cc]opy and paste")),
        ("what a file of React's asks for first: a part of Rask's is there", new(@"\AImport the `")),
        ("a hook of React's", new(@"`?\buse[A-Z]\w+")),
        ("a question whose answer is about React", new(@"\A\*\*[^*]+\?\*\*\z")),
        ("time zones and hydration: a day in Rask is a DateOnly", new(@"[Tt]ime ?[Zz]one|[Hh]ydrat")),
        ("drawing one element as another: in Rask an address makes a link, and a trigger holds its button", new(@"`render`|`buttonVariants`|nativeButton|custom link component")),
        ("the space around an icon or a spinner: in Rask its place among the children says it", new(@"`?data-icon")),
        ("what a control and its field are marked with: in Rask the form marks them", new(@"`(?:aria|data)-(?:invalid|disabled)`")),
        ("state kept in a pair of props: in Rask a member is bound", new(@"`on(?:Open|Value|Checked|Selected|Month)?Change`|`onSelect`|`errors`|react-hook-form")),
        ("the documentation of the library under shadcn's component", new(@"\]\(https?://(?:base-ui\.com|react-day-picker|daypicker|tanstack|(?:www\.)?npmjs|github\.com|input-otp|cmdk|ui\.shadcn)|chrono-node|cmdk|@tanstack|DayPicker|recharts|date-fns")),
        ("a page of shadcn's about React's form libraries or its other sites", new(@"\]\(/(?:docs/(?:forms|ai-elements|rtl|installation|changelog)|(?!docs/))")),
        ("an element of React's, alone", new(@"\A`<[A-Z]\w* [^`]*/>`\z")),
        ("how TanStack Table is written", new(@"@tanstack|[Tt]an[Ss]tack|`table\.|`row\.|`header`|`cell`|`actions`|[Ff]eatures object|Table Features|`\w+Feature`|[Ff]lexRender|`useTable`|row model|columns definition|visibility API")),
        ("props handed on to Base UI", new(@"passed through|accepts all|accepts the props of|Base UI")),
        ("React's theme provider: in Rask the page's head begins with the script that knows the theme", new(@"[Tt]heme ?[Pp]rovider")),
        ("what a toast is, said in an object: in Rask it is the method that says it, Toast.Success, and the steps after it", new(@"`actionProps`|`type` option|`success`, `info`")),
        ("React's direction provider: in Rask the page says its direction, and every part reads it", new(@"[Dd]irection ?[Pp]rovider|RTL (?:mode|section)|useDirection|language selector")),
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
        var bare = Regex.Replace(block, @"</?(?:Callout|CodeCollapsibleWrapper|Steps?)\b[^>]*>|<Kbd>|</Kbd>", "").Trim();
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

    private string Sentences(string page, string text, IReadOnlySet<string> steps)
    {
        var sentences = Regex.Split(text, @"(?<=[a-z0-9)`*][.!?](?:\*\*)?)\s+(?=[A-Z`*\[])").Select(static s => s.Trim()).Where(static s => s.Length > 0).ToList();
        var said = sentences.Select(sentence => One(page, sentence, steps)).ToList();
        for (var i = 1; i < said.Count; i++)
        {
            // What speaks of a sentence that is not there: "This is the default.", or the question it answered.
            if (said[i - 1].Length == 0 && said[i].Length > 0 && Regex.IsMatch(sentences[i], @"\A(?:(?:This|It) is|Use it)\b"))
            {
                Drop(i);
                said[i] = "";
            }
            else if (said[i].Length == 0 && said[i - 1].Length > 0 && sentences[i - 1].EndsWith('?'))
            {
                Drop(i - 1);
                said[i - 1] = "";
            }
        }

        return string.Join(' ', said.Where(static s => s.Length > 0));

        void Drop(int at) => Left.Add((page, "a sentence about one that is left out", sentences[at]));
    }

    private string One(string page, string sentence, IReadOnlySet<string> steps)
    {
        sentence = Regex.Replace(sentence, @"(?:, | and | )built using [A-Z]\w*(?: [A-Z]\w*)*(?=[.,])", ""); // the library under shadcn's
        sentence = Regex.Replace(sentence, @"\bRecharts components\b|\bcomponents from Recharts\b", "the parts of `Chart`");
        if (LeftOut.FirstOrDefault(rule => rule.When.IsMatch(sentence)) is { About: { } about })
        {
            Left.Add((page, about, sentence));
            return "";
        }

        // A link goes to our page, or is its words; <Spinner /> is Spinner; variant="outline" is .Outline; `size` is .Size where a part has it.
        var plain = Regex.Replace(sentence, @"\[([^\]]+)\]\(/docs/(?:components/(?:base/|radix/)?|utils/)?([\w-]+)(?:/\w+)?(?:#[\w-]+)?\)", m => documented.Contains(m.Groups[2].Value) ? $"[{m.Groups[1].Value}]({m.Groups[2].Value}.md)" : m.Groups[1].Value);
        plain = Regex.Replace(plain, @" for React(?=\.)", "");
        plain = Regex.Replace(plain, @"\AA provider component that (\w)", static m => m.Groups[1].Value.ToUpperInvariant()); // the page itself does
        plain = Regex.Replace(plain, @"\bbehavior props\b", "steps");
        plain = Regex.Replace(plain, @"\bthe following props\b", "the following steps");
        plain = Regex.Replace(plain, @"\AThis prop\b", "It");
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
