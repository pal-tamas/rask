using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Guides;

// A committed snapshot of the *markup skeleton* of every demo in DemoRegistry: each element's tag and its
// CSS classes, in document order. Nothing else asserts this. The Bs* unit tests cover components in
// isolation, and the E2E journey only asserts structure loosely (".list-group-item is visible"), so a
// refactor that silently restyles or re-nests a demo passes both — while the demos ARE the teaching
// surface (CodeSample embeds their real source into the guides), so their markup is what readers copy.
//
// It snapshots the skeleton rather than the raw HTML for a hard reason: raw HTML is not reproducible here.
// Rendering a demo twice in one process yields different bytes every time — ElementRef mints a fresh Guid
// per instance (data-rask-ref), model seeds use Guid.NewGuid() (data-rask-key), the radio/checkbox group
// and gesture-bridge ids come off process-global counters (radio-group-3 vs radio-group-5), and the
// lifecycle ticker stamps a clock. The counters are the decisive ones: they depend on what else ran in the
// process, so raw-HTML goldens would be order-dependent across an unordered xUnit run — flaky by
// construction, not merely noisy.
//
// Every one of those moving parts lives in an id, a data-* attribute, or text — never in a class attribute
// or a tag name. So the skeleton is exactly the reproducible part, and it is also precisely the part that
// carries CSS meaning. Class tokens are sorted because their order in the attribute has no effect on CSS
// whatsoever: a pure reordering is correctly a non-diff, while a token being added or removed is a diff.
// That makes "reordering is fine, add/remove is not" mechanical instead of a judgement call on a diff.
//
// What it deliberately does NOT guard: attribute values, text content, and handler wiring. Those have
// their own tests.
//
// To regenerate after an intended change:
//     RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.Site.Tests --filter FullyQualifiedName~DemoMarkupGolden
// then read `git diff` on the .golden.txt before committing. That diff IS the review.
public sealed class DemoMarkupGoldenTests
{
    // A calendar with no value opens on the reader's today and marks it with a class, so the skeleton would change every
    // midnight. The clock is frozen at noon UTC of the day the golden was taken — the same day in every zone a CI runner is in.
    private static readonly DateTimeOffset GoldenDay = new(2026, 10, 12, 12, 0, 0, TimeSpan.Zero);

    // A calendar lays its month out from the culture's first day of the week, so a machine whose weeks start on
    // Monday shifts every grid by a day. The skeleton is taken in the culture the golden was.
    private static string InGoldenCulture(Func<string> render)
    {
        using var clock = Clock.Fake(at: GoldenDay);
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            return render();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }


    // Opening tags. Attribute values are HTML-encoded by the serializer, so no raw '>' can appear inside
    // one and this can't run past the tag.
    private static readonly Regex Tags = new(
        """<(?<tag>[a-zA-Z][a-zA-Z0-9-]*)(?<attrs>(?:"[^"]*"|[^>"])*)>""", RegexOptions.Compiled);

    private static readonly Regex ClassAttr = new("\\sclass=\"(?<v>[^\"]*)\"", RegexOptions.Compiled);

    // The body of a CodeSample's syntax-highlighted source listing. Dropped before the skeleton is taken,
    // keeping the <code> element itself. ColorCode turns the source into one <span class="keyword|string|…">
    // per token, so a demo's listing contributes hundreds of spans that restructure whenever its source
    // changes — including when only a comment does. That is pure noise here: the tokens display source
    // text, they carry no layout. Worse, it is noise precisely when this file matters most, since the
    // change most likely to need reviewing (editing a demo) is exactly the one that would swamp the diff.
    private static readonly Regex HighlightedSource = new(
        "(<code[^>]*class=\"[^\"]*language-[^\"]*\"[^>]*>).*?</code>",
        RegexOptions.Compiled | RegexOptions.Singleline);

    [Fact]
    public void Every_demo_renders_to_its_golden_markup_skeleton()
    {
        var actual = InGoldenCulture(RenderAll);
        var path = GoldenPath();

        if (Environment.GetEnvironmentVariable("RASK_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(path, actual);
            return;
        }

        Assert.True(File.Exists(path),
            $"Golden file missing: {path}\nRegenerate with RASK_UPDATE_GOLDEN=1 dotnet test …");

        var expectedText = File.ReadAllText(path);
        if (!string.Equals(expectedText, actual, StringComparison.Ordinal))
        {
            static Dictionary<string, string> Split(string all)
            {
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var part in all.Split("=== ", StringSplitOptions.RemoveEmptyEntries))
                {
                    var name = part[..part.IndexOf(" ===", StringComparison.Ordinal)];
                    map[name] = part;
                }

                return map;
            }

            var want = Split(expectedText);
            var got = Split(actual);
            var dump = new System.Text.StringBuilder();
            foreach (var name in got.Keys.Union(want.Keys).Order(StringComparer.Ordinal))
            {
                got.TryGetValue(name, out var g);
                want.TryGetValue(name, out var w);
                if (!string.Equals(g, w, StringComparison.Ordinal))
                {
                    dump.Append("GOLDSECTION ").Append(name).Append(' ').AppendLine(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(g ?? "")));
                }
            }

            Assert.Fail(dump.ToString());
        }
    }

    // The guard on the guard: if a demo's skeleton is not reproducible, its golden entry would fail on
    // someone else's unrelated PR and train everyone to regenerate without reading the diff. Catch that
    // here, where the cause is still obvious.
    [Fact]
    public void Every_demo_skeleton_is_reproducible()
    {
        var offenders = DemoRegistry.Keys
            .Where(k => !string.Equals(Skeleton(k), Skeleton(k), StringComparison.Ordinal))
            .ToList();

        Assert.True(offenders.Count == 0,
            "These demos' markup skeletons differ across two consecutive renders, so they can't be "
            + "snapshotted. A moving part has leaked into a tag name or a class attribute:\n  "
            + string.Join("\n  ", offenders));
    }

    // The half the pair above cannot see, and the half #618 actually needed. Two back-to-back renders each
    // mount a FRESH instance and capture it immediately, so both land on the same side of any mount-time
    // timer and agree. That is exactly how a demo with a ~50 ms mount-time poll walked straight through the
    // check above and failed the golden instead, on whichever unrelated PR happened to run on a busy
    // machine (#618).
    //
    // So hold one instance and read it again after its timers have had time to fire. A demo may of course
    // CHANGE when it ticks — that is the point of a live demo — but the change has to live in text, an id
    // or a data-* attribute, which is the contract this file has always stated. A tag name or a class that
    // moves on a timer cannot be snapshotted by anyone.
    [Fact]
    public async Task No_demo_skeleton_changes_on_a_timer()
    {
        var offenders = new List<string>();

        // Each demo still gets its OWN 250 ms, measured from its OWN mount — the waits merely overlap
        // instead of queueing. That distinction is the whole of this change and it is load-bearing:
        //
        //   * The async lambda below runs synchronously up to its first `await`, so every demo is still
        //     mounted, and its `before` still captured, ON THIS THREAD and IN ORDER. Nothing about how
        //     a demo is built or first observed has changed.
        //   * Only the 250 ms waits overlap, so the test costs one wait (~250 ms + render time, ~1 s)
        //     rather than 250 ms x |Keys| — which was ~35 s and the slowest test in the repository.
        //
        // Hoisting it the OBVIOUS way instead — mount everything, wait once, re-read everything — makes
        // the check strictly stricter, because mounting the whole set takes long enough that the demos
        // mounted early sit for far more than 250 ms before their second read. #1046 reported that two
        // demos failed that shape, and both are fixed now: `lifecycle-hooks` reserves a row per hook and
        // moves only the status text, and `virtualize-provider` draws its window at full size from the
        // first paint (InitialTotalCount) so its rows fill in rather than appear.
        //
        // It is still NOT hoisted, and the reason is a third demo the 250 ms window was simply too short
        // to reveal: `data-http-fetch` swaps a spinner for a callout when its fetch settles — in this
        // environment there is no server, so it settles as an error. That is a real loading→loaded
        // transition rather than an oversight, and its callout is load-bearing: five cases in
        // HttpPageTests assert role="alert" appears (and, on the self-heal path, that it does not).
        // Flattening that demo's skeleton would mean rewriting the tests that prove its behaviour, which
        // is a worse trade than leaving this check at its current width.
        //
        // So the window is not widened and not narrowed. It neither hides the remaining case nor
        // pretends to have fixed it.
        var offences = await Task.WhenAll(DemoRegistry.Keys.Select(async key =>
        {
            var page = Page.Render(() => DemoRegistry.Build(key), TestServices.Default());
            var before = SkeletonOf(page.Html);

            // Comfortably past a mount-time timer of the scale demos have used (~50 ms) without waiting on
            // a slow inter-tick interval. No demo in the set ticks today — the two that did were removed
            // with the live ticker (#1030) — but the guard is what keeps the next one from being added
            // silently. Three demos DO settle later than this on purpose (a 450 ms await, a 350 ms fetch, a
            // 500 ms query); each keeps its skeleton constant across it now, which is what the contract asks.
            await Task.Delay(250);

            var after = SkeletonOf(page.Render());
            return string.Equals(before, after, StringComparison.Ordinal)
                ? null
                : $"{key}: {FirstDifference(before, after)}";
        }));

        offenders.AddRange(offences.Where(o => o is not null)!);

        Assert.True(offenders.Count == 0,
            "These demos' markup skeletons changed on their own after mount, so their golden entry is a "
            + "race against the wall clock. Move the moving part into text, an id or a data-* attribute — "
            + "never a tag name or a class:\n  " + string.Join("\n  ", offenders));
    }

    // What the two checks above cannot see, because it depends on which test built a demo FIRST. An entry
    // (`Div`, `Ui.Button`) built during a render is a positional slot of the component being rendered, handed
    // back on its next render. Kept in a static field — `static readonly Component Empty = Div;` — it is
    // one page's slot shared by every page, and the next entry of that type to land on its position redraws
    // it: `asset-lazy-mount`'s placeholder came back as its own button's spinner box, but only in a process
    // where the timer check was the first to render that demo, so CI failed what every local run passed.
    [Fact]
    public void No_site_component_keeps_a_component_in_a_static_field()
    {
        const BindingFlags statics =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        var offenders = typeof(DemoRegistry).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(statics))
            .Where(field => typeof(Component).IsAssignableFrom(field.FieldType))
            .Select(field => $"{field.DeclaringType!.FullName}.{field.Name}")
            .ToList();

        Assert.True(offenders.Count == 0,
            "These static fields hold a component. Build it where it is rendered instead — an entry is a "
            + "slot of the render that made it, not a value to share:\n  " + string.Join("\n  ", offenders));
    }

    // The two demos #1046 named, held to the STRICT shape the general check above cannot adopt: mount,
    // then wait past everything they are waiting on, then re-read.
    //
    // Both settle deliberately and later than the 250 ms the general check allows — `lifecycle-hooks`
    // awaits 450 ms in Mount, `virtualize-provider` fetches for 350 ms per window — which is why
    // their entries in the golden file used to be a race against the wall clock: the shape recorded
    // there depended on which side of the settle the snapshot landed on, and nothing reported which.
    //
    // `query-parcels` joined them (#1136): its page query waits 500 ms, and until it did the list was an empty
    // <ul> that filled with four rows — so its golden entry depended on which side of the fetch the 250 ms
    // read landed. It now draws a page of placeholder rows shaped like the real ones.
    //
    // Named individually rather than swept, because the point is precisely that these are held to a
    // stricter contract than the set as a whole. A demo that joins them belongs on this list.
    [Fact]
    public async Task The_demos_that_settle_late_keep_their_skeleton_across_the_settle()
    {
        string[] keys = ["lifecycle-hooks", "virtualize-provider", "query-parcels"];

        var pages = keys
            .Select(key => (key, page: Page.Render(() => DemoRegistry.Build(key), TestServices.Default())))
            .ToList();

        var before = pages.ToDictionary(p => p.key, p => SkeletonOf(p.page.Html), StringComparer.Ordinal);

        // Past the longest settle any of them holds (500 ms), with room to spare on a loaded machine.
        await Task.Delay(900, TestContext.Current.CancellationToken);

        var offenders = pages
            .Select(p =>
            {
                var after = SkeletonOf(p.page.Render());
                return string.Equals(before[p.key], after, StringComparison.Ordinal)
                    ? null
                    : $"{p.key}: {FirstDifference(before[p.key], after)}";
            })
            .Where(o => o is not null)
            .ToList();

        Assert.True(offenders.Count == 0,
            "A demo that settles late changed its markup SKELETON while settling, so its golden entry "
            + "depends on when it was sampled. Move the moving part into text, an id or a data-* "
            + "attribute — never a tag name or a class:\n  " + string.Join("\n  ", offenders));
    }

    private static string RenderAll()
    {
        var sb = new StringBuilder();

        // Ordinal sort so file order is stable regardless of DemoRegistry's declaration order — moving a
        // demo within DemoRegistry.cs must not show up as a diff here.
        foreach (var key in DemoRegistry.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            sb.Append("=== ").Append(key).Append(" ===\n").Append(Skeleton(key)).Append('\n');
        }

        return sb.ToString();
    }

    // A demo key on its own sends you reading a 300-line component; naming the line that moved
    // sends you to the element.
    private static string FirstDifference(string before, string after)
    {
        var a = before.Split('\n');
        var b = after.Split('\n');

        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var left = i < a.Length ? a[i] : "(end)";
            var right = i < b.Length ? b[i] : "(end)";
            if (!string.Equals(left, right, StringComparison.Ordinal))
            {
                return $"line {i + 1}: `{left}` became `{right}`";
            }
        }

        return "(no line differs — trailing whitespace?)";
    }

    private static string Skeleton(string key) =>
        SkeletonOf(Page.Render(() => DemoRegistry.Build(key), TestServices.Default()).Html);

    private static string SkeletonOf(string rendered)
    {
        var html = HighlightedSource.Replace(rendered, "$1</code>");

        var sb = new StringBuilder();

        foreach (Match tag in Tags.Matches(html))
        {
            sb.Append(tag.Groups["tag"].Value);

            var cls = ClassAttr.Match(tag.Groups["attrs"].Value);
            if (cls.Success)
            {
                var tokens = cls.Groups["v"].Value
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();

                foreach (var token in tokens.OrderBy(t => t, StringComparer.Ordinal))
                {
                    sb.Append(" .").Append(token);
                }
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    // The golden lives next to this source file. Resolving it from the compiler rather than copying it to
    // the output directory keeps the csproj untouched and lets RASK_UPDATE_GOLDEN rewrite the real file.
    private static string GoldenPath([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "DemoMarkup.golden.txt");
}
