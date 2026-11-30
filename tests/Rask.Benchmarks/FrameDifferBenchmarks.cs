using System.Text;
using BenchmarkDotNet.Attributes;
using Rask.Core;
using Rask.Core.Live;

namespace Rask.Benchmarks;

using static Rask.Benchmarks.Markup;

// Isolates the FrameDiffer keyed-reconciliation cost. The before/after frame streams are
// pre-built in [GlobalSetup], so each [Benchmark] body measures ONLY the diff — no tree
// build, no serialize. That makes the scratch-pooling allocation win visible independently
// of the per-iteration tree-build cost that dominates PayloadBytesPerUpdate.
//
// The Reused vs Fresh pair is the headline comparison:
//   - Reused threads ONE DiffScratch across calls — the steady-state per-session path
//     (SessionRenderCache owns the scratch). The keyed reconcile allocates only the EditOp
//     path arrays (intentional wire data); the key maps, surviving/live lists, the LIS set,
//     and the permutation buffers are pooled / ArrayPool-rented.
//   - Fresh allocates a DiffScratch per call — approximates the pre-pooling profile (every
//     keyed parent rebuilding its working set from scratch).
[MemoryDiagnoser]
public partial class FrameDifferBenchmarks
{
    private readonly List<EditOp> _ops = new(64);
    private readonly FrameDiffer.DiffScratch _scratch = new();
    private RenderFrame[] _afterReorder = null!;
    private string _afterReorderHtml = "";
    private RenderFrame[] _afterReverse = null!;
    private string _afterReverseHtml = "";
    private RenderFrame[] _afterText = null!;

    // Realistic partial-shuffle shapes the 2-swap / full-reverse pair didn't cover. TopNRerank
    // reverses just the first 10 rows (a table sort that only reranks the head) — a localized
    // permutation with a near-full LIS, so only ~10 rows are off-LIS and the move loop stays
    // sub-quadratic. AppendWithDeletes drops every 10th row and appends the same number of new keys
    // at the tail (a feed/log churn) — survivors keep order, so it's removes + inserts, not moves.
    private RenderFrame[] _afterTopN = null!;
    private string _afterTopNHtml = "";
    private RenderFrame[] _afterAppendDel = null!;
    private string _afterAppendDelHtml = "";

    private RenderFrame[] _before = null!;

    // Rows nothing keys, under a heading. A callout arrives between the heading and the rows' list (one
    // run among siblings of other tags), a row arrives at the top of the list (one run among same-tag
    // siblings, which is scored), and a row is appended (the tail the positional walk already wrote).
    private RenderFrame[] _beforeUnkeyed = null!;
    private RenderFrame[] _afterCallout = null!;
    private string _afterCalloutHtml = "";
    private RenderFrame[] _afterPrepend = null!;
    private string _afterPrependHtml = "";
    private RenderFrame[] _afterAppend = null!;
    private string _afterAppendHtml = "";

    // Raw-tainted guide-page shape: a "sample" container mixing a Raw block (highlighted code) with a
    // sibling status node whose text changes. Pre-fix this forced a full-document morph on EVERY such
    // update (the flaky, expensive path on guide/CodeSample pages); now the differ ships one scoped
    // MorphSubtree op. Measures the diff-time cost of that path (walk + rollback + single op emit).
    private const string HighlightedCode =
        "<span class=\"k\">public</span> <span class=\"k\">class</span> <span class=\"t\">Counter</span>" +
        " : <span class=\"t\">Component</span> { <span class=\"k\">public</span> <span class=\"k\">int</span>" +
        " <span class=\"p\">Count</span> { <span class=\"k\">get</span>; <span class=\"k\">set</span>; }" +
        " <span class=\"k\">public</span> <span class=\"k\">override</span> <span class=\"t\">Component</span>" +
        " <span class=\"m\">Render</span>() =&gt; <span class=\"m\">Div</span>()[<span class=\"m\">Span</span>()" +
        "[<span class=\"p\">Count</span>.<span class=\"m\">ToString</span>()]]; }";

    private RenderFrame[] _beforeGuide = null!;
    private RenderFrame[] _afterGuide = null!;
    private string _afterGuideHtml = "";

    // Insert scenario: a sparse list (even keys only) grows into the full list, so every odd
    // key is an InsertSubtree carrying its freshly-sliced HTML fragment. _fullHtml is the diff's
    // newHtml source, so each insert op runs FrameDiffer.SliceHtml (one Substring per inserted row).
    private RenderFrame[] _beforeSparse = null!;
    private RenderFrame[] _afterFull = null!;
    private string _fullHtml = "";

    // 5000 exposes the ReverseReorder move loop's O(n²) at scale (a full reversal has an LIS of 1,
    // so ~n rows are off-LIS and each emits a move via live.IndexOf/RemoveAt/Insert — each O(n)).
    // Guards the scale claim; the sub-quadratic rework (an order-statistics structure over `live`) is
    // deferred — see the loop in FrameDiffer.cs.
    [Params(100, 1000, 5000)] public int RowCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var order = new int[RowCount];
        for (var i = 0; i < RowCount; i++)
        {
            order[i] = i;
        }

        _before = FramesOf(BuildKeyedList(order, -1));

        // Reorder: swap two entries (same shape as PayloadBytesPerUpdate.KeyedList100Reorder).
        var reordered = (int[])order.Clone();
        (reordered[5], reordered[RowCount - 5]) = (reordered[RowCount - 5], reordered[5]);
        (_afterReorder, _afterReorderHtml) = FramesAndHtmlOf(BuildKeyedList(reordered, -1));

        // Full reverse: the worst case for the keyed move loop. A reversed permutation has an LIS
        // of length 1, so n-1 rows are off-LIS and each emits a move — the loop's per-move
        // live.IndexOf + live.Insert (each O(n)) then makes the whole step O(n²). The two-swap
        // Reorder above only ever moves a couple of rows, so it never surfaced this cost.
        var reversed = (int[])order.Clone();
        Array.Reverse(reversed);
        (_afterReverse, _afterReverseHtml) = FramesAndHtmlOf(BuildKeyedList(reversed, -1));

        // Same key order, one kept row's inner text changed — exercises the keyed step-5
        // inner-diff recursion (the path that re-enters DiffSiblings under a keyed parent).
        _afterText = FramesOf(BuildKeyedList(order, RowCount / 2));

        // Sparse → full: even keys present before, all keys after, so the odd keys insert.
        var evenOrder = new int[(RowCount + 1) / 2];
        for (var i = 0; i < evenOrder.Length; i++)
        {
            evenOrder[i] = i * 2;
        }

        _beforeSparse = FramesOf(BuildKeyedList(evenOrder, -1));
        (_afterFull, _fullHtml) = FramesAndHtmlOf(BuildKeyedList(order, -1));

        // Top-N rerank: reverse only the first 10 rows; the rest keep their order.
        var topN = (int[])order.Clone();
        Array.Reverse(topN, 0, Math.Min(10, RowCount));
        (_afterTopN, _afterTopNHtml) = FramesAndHtmlOf(BuildKeyedList(topN, -1));

        // Append-with-deletes: drop every 10th key, append that many fresh keys at the tail.
        var kept = new List<int>(RowCount);
        var removed = 0;
        for (var i = 0; i < RowCount; i++)
        {
            if (i % 10 == 9)
            {
                removed++;
                continue;
            }

            kept.Add(order[i]);
        }

        for (var i = 0; i < removed; i++)
        {
            kept.Add(RowCount + i); // brand-new keys → InsertSubtree at the tail
        }

        (_afterAppendDel, _afterAppendDelHtml) = FramesAndHtmlOf(BuildKeyedList(kept.ToArray(), -1));

        _beforeUnkeyed = FramesOf(BuildUnkeyedList(0, RowCount, false));
        (_afterCallout, _afterCalloutHtml) = FramesAndHtmlOf(BuildUnkeyedList(0, RowCount, true));
        (_afterPrepend, _afterPrependHtml) = FramesAndHtmlOf(BuildUnkeyedList(-1, RowCount, false));
        (_afterAppend, _afterAppendHtml) = FramesAndHtmlOf(BuildUnkeyedList(0, RowCount + 1, false));

        // Raw-tainted guide page: only the status text changes; the Raw code block is unchanged.
        _beforeGuide = FramesOf(BuildGuidePage(1));
        (_afterGuide, _afterGuideHtml) = FramesAndHtmlOf(BuildGuidePage(2));
    }

    [Benchmark(Baseline = true)]
    public int Reorder_ReusedScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterReorder, _ops, _scratch, out _, _afterReorderHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int Reorder_FreshScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterReorder, _ops, new FrameDiffer.DiffScratch(), out _, _afterReorderHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int ReverseReorder_ReusedScratch()
    {
        // Worst-case keyed reorder: ~n moves, so this is the benchmark that actually exercises the
        // O(n²) move loop (live.IndexOf + live.Insert per off-LIS row).
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterReverse, _ops, _scratch, out _, _afterReverseHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int TopNRerank_ReusedScratch()
    {
        // Localized permutation: only the first 10 rows move, so the LIS is ~n and the move loop
        // touches a handful of rows — the realistic table-sort case that stays well sub-quadratic.
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterTopN, _ops, _scratch, out _, _afterTopNHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int AppendWithDeletes_ReusedScratch()
    {
        // Feed/log churn: every 10th row removed, the same count of new keys appended. Survivors keep
        // order (no moves), so this measures keyed remove + tail-insert reconcile, not the move loop.
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterAppendDel, _ops, _scratch, out _, _afterAppendDelHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int NoChange_ReusedScratch()
    {
        // Identical streams: 0 ops, but still rents a bundle and populates the key maps —
        // measures the per-keyed-parent collection overhead with nothing to emit.
        _ops.Clear();
        FrameDiffer.Diff(_before, _before, _ops, _scratch, out _);
        return _ops.Count;
    }

    [Benchmark]
    public int TextInKeptRow_ReusedScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_before, _afterText, _ops, _scratch, out _);
        return _ops.Count;
    }

    [Benchmark]
    public int InsertRows_ReusedScratch()
    {
        // Every odd key inserts, so this measures the per-InsertSubtree HTML SliceHtml cost
        // (one Substring of _fullHtml per inserted row) on top of the keyed reconcile.
        _ops.Clear();
        FrameDiffer.Diff(_beforeSparse, _afterFull, _ops, _scratch, out _, _fullHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int RawGuidePage_ReusedScratch()
    {
        // The status node changed at a Raw-tainted level → the differ rolls back the positional ops and
        // emits ONE scoped MorphSubtree at the sample container. Pre-fix this whole render was discarded
        // and the full document shipped; now it's a single trusted diff op.
        _ops.Clear();
        FrameDiffer.Diff(_beforeGuide, _afterGuide, _ops, _scratch, out _, _afterGuideHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int CalloutAboveUnkeyedRows_ReusedScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_beforeUnkeyed, _afterCallout, _ops, _scratch, out _, _afterCalloutHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int PrependUnkeyedRow_ReusedScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_beforeUnkeyed, _afterPrepend, _ops, _scratch, out _, _afterPrependHtml);
        return _ops.Count;
    }

    [Benchmark]
    public int AppendUnkeyedRow_ReusedScratch()
    {
        _ops.Clear();
        FrameDiffer.Diff(_beforeUnkeyed, _afterAppend, _ops, _scratch, out _, _afterAppendHtml);
        return _ops.Count;
    }

    private static Component BuildUnkeyedList(int first, int end, bool callout)
    {
        var rows = new List<Component>(end - first);
        for (var i = first; i < end; i++)
        {
#pragma warning disable RASK022 // rows nothing keys are what this measures
            rows.Add(Li.Class("line")[Span[$"Item {i}"], A.Href($"/item/{i}")["open"]]);
#pragma warning restore RASK022
        }

        return Div.Class("page")[
            H1["Items"],
            callout ? Div.Class("callout")["Saved"] : null,
            Ul.Class("list")[rows]
        ];
    }

    // A guide-page section: a "sample" container mixing a Raw code block with a sibling status node.
    private static Component BuildGuidePage(int status) =>
        Div.Class("guide")[
            Div.Class("sample").Id("sample")[
                Raw.Value(HighlightedCode),
                Div.Class("status").Id("demo-status")[$"count: {status}"]
            ]
        ];

    private static Component BuildKeyedList(int[] order, int textRow)
    {
        var rows = new List<Component>(order.Length);
        for (var i = 0; i < order.Length; i++)
        {
            var idx = order[i];
            // textRow flips one row's inner text so the text scenario has a single deep
            // change to recurse into; -1 leaves every row stable.
            var label = idx == textRow ? $"Item {idx}!" : $"Item {idx}";
            rows.Add(Div.Key(idx)[Span[label]]);
        }

        return Div.Class("list")[rows];
    }

    private static RenderFrame[] FramesOf(Component tree) => FramesAndHtmlOf(tree).Frames;

    private static (RenderFrame[] Frames, string Html) FramesAndHtmlOf(Component tree)
    {
        var writer = new FrameWriter();
        var sb = new StringBuilder(8192);
        using (FrameSinkScope.Push(writer))
        {
            HtmlSerializer.Serialize(tree, sb);
        }

        var span = writer.WrittenSpan;
        var copy = new RenderFrame[span.Length];
        span.CopyTo(copy);
        return (copy, sb.ToString());
    }
}
