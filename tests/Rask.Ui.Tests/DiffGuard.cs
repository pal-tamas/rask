using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Rask.Core.Live;
using Rask.Testing;
using Xunit.v3;
using Rendered = Rask.Testing.Rendered;

[assembly: UiTests.DiffGuard]

namespace UiTests;

/// <summary>
///     Every state change any test here drives is held to what a live session may answer it with: a diff that names the nodes that changed. A change
///     answered with the whole page fails the test that drove it, and so does one answered by sending a parent's children again as markup.
/// </summary>
/// <remarks>
///     A whole page for a keypress is tens of kilobytes where a diff is a few hundred bytes, and it lands on top of whatever the reader typed since. A
///     parent whose children travel whole has them paired by position when they land, so no part of the kit may cost that either: one child that comes or
///     goes among siblings that still match is followed as it is, and one that changes element, or several that come and go apart from each other, are
///     keyed (see <c>https://rask.sh/docs/building-components/</c>). Two such answers are the change itself and pass: a parent's only child, and the strokes
///     of an icon.
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class DiffGuardAttribute : BeforeAfterTestAttribute
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Refused = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, ConcurrentQueue<MorphedParent>> Morphed = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Sent = new(StringComparer.Ordinal);

    [ModuleInitializer]
    internal static void WatchEveryPage() => Rendered.Watching = static () => new Watch(TestContext.Current.Test?.UniqueID);

    /// <summary>The changes the running test has driven so far that a session would answer with the whole page.</summary>
    internal static IReadOnlyCollection<string> FullPages() =>
        TestContext.Current.Test?.UniqueID is { } id && Refused.TryGetValue(id, out var refused) ? refused : [];

    /// <summary>
    ///     What each render after the first sent, in order: the text of every op of it — markup, a text, an attribute's
    ///     value. A render that changed nothing sends nothing and is not here.
    /// </summary>
    internal static IReadOnlyList<string> Frames() =>
        TestContext.Current.Test?.UniqueID is { } id && Sent.TryGetValue(id, out var sent) ? [.. sent] : [];

    /// <summary>The parents whose children the running test's changes sent again as markup, in the order they went.</summary>
    internal static IReadOnlyCollection<MorphedParent> Morphs() =>
        TestContext.Current.Test?.UniqueID is { } id && Morphed.TryGetValue(id, out var morphed) ? morphed : [];

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        Sent.TryRemove(test.UniqueID, out _);
        var wholePages = Refused.TryRemove(test.UniqueID, out var refused);
        var morphs = Morphed.TryRemove(test.UniqueID, out var morphed);
        if (wholePages)
        {
            Assert.Fail(
                "A state change this test drove would be answered with the WHOLE PAGE instead of a diff. Key the child "
                + "that comes and goes or changes element:\n  " + string.Join("\n  ", refused!.Distinct(StringComparer.Ordinal)));
        }

        if (morphs)
        {
            Assert.Fail(
                "A state change this test drove would be answered by sending a parent's children again as markup, "
                + "paired by position when they land, instead of a diff of the nodes that changed. Key the child that "
                + "changes element, and its siblings:\n  "
                + string.Join("\n  ", morphed!.Select(static m => m.ToString()).Distinct(StringComparer.Ordinal)));
        }
    }

    /// <summary>A parent whose children went out as markup: where it is below the body, and that markup.</summary>
    internal readonly record struct MorphedParent(string Path, string Markup)
    {
        public override string ToString() => $"the children of {Path} ({Markup.Length} chars) {Cut(Markup)}";
    }

    // A parent's only child, or the strokes of an icon: no sibling can take another's place.
    private static bool IsTheChange(string markup)
    {
        var children = HtmlTree.Parse(markup).Children;
        return children.Count == 1 || children.All(static child => child.Tag is "path" or "circle" or "line" or "rect" or "polyline" or "polygon" or "ellipse");
    }

    private static string Cut(string markup) => markup.Length <= 120 ? markup : markup[..120] + "…";

    // One page's renders. The walk is wrapped in a <body> frame, as a real page's is: the differ trusts an
    // append or a truncation only below the document's own level, and a component under test would be at it.
    private sealed class Watch(string? test) : IRenderWatch
    {
        private readonly SessionRenderCache _cache = new();
        private readonly List<EditOp> _ops = [];
        private FrameWriter? _frames;
        private int _body;

        public FrameWriter Frames()
        {
            _frames = _cache.PrepareCurrentBuffer();
            _body = _frames.OpenElement("body", null, false, 0);

            return _frames;
        }

        public void Rendered(string html)
        {
            _frames!.CloseElement(_body, html.Length);
            if (!_cache.TryComputeDiff(_ops, html) || test is null)
            {
                return;
            }

            if (_ops.Count > 0)
            {
                Sent.GetOrAdd(test, static _ => new ConcurrentQueue<string>())
                    .Enqueue(string.Concat(_ops.Select(op => op.HtmlStart >= 0 ? html[op.HtmlStart..op.HtmlEnd] : op.Value)));
            }

            foreach (var op in _ops.Where(op => !LiveDiffGate.DiffOpsAreClientSupported([op])))
            {
                Refused.GetOrAdd(test, static _ => new ConcurrentQueue<string>()).Enqueue(Describe(op, html));
            }

            foreach (var op in _ops.Where(static op => op.Kind == EditOpKind.MorphSubtree))
            {
                var sent = op.Value ?? html[op.HtmlStart..op.HtmlEnd];
                if (!IsTheChange(sent))
                {
                    Morphed.GetOrAdd(test, static _ => new ConcurrentQueue<MorphedParent>()).Enqueue(new MorphedParent(string.Join('/', op.Path.Skip(1)), sent));
                }
            }

            if (_cache.LastDiffForcedFullHtml)
            {
                Refused.GetOrAdd(test, static _ => new ConcurrentQueue<string>()).Enqueue("raw markup beside siblings at the document's own level");
            }
        }

        private static string Describe(EditOp op, string html) =>
            op.Kind + " at " + string.Join('/', op.Path.Skip(1))
            + (op.HtmlStart >= 0 ? " " + Cut(html[op.HtmlStart..op.HtmlEnd]) : string.Empty);
    }
}
