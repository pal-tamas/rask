using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Components;
using Rask.Core.HeadAssets;
using Rask.Core.Live;

namespace Rask.Core;

internal static class HtmlSerializer
{
    // Chars guaranteed to be left alone by HtmlEncoder.Default. The default encoder
    // is XSS-conservative — it encodes everything outside this narrow safe list,
    // including '+', '[', ']', '{', '}', ';', etc. plus any non-ASCII. Matching the
    // encoder's *actual* output requires staying inside this set. The intersection
    // covers the vast majority of attribute values and text content typical of a
    // Rask render (ids, classes, label text, paths, numbers).
    internal static readonly SearchValues<char> SafeAsciiForHtml = SearchValues.Create(
        "abcdefghijklmnopqrstuvwxyz" +
        "ABCDEFGHIJKLMNOPQRSTUVWXYZ" +
        "0123456789" +
        " -._/:,?!()*=#%");

    // Phase B: set true whenever a user component is serialized, so an enclosing component can tell
    // whether its subtree is pure elements (safe to cache + replay from frames) or contains a nested
    // user component that could go dirty independently (must keep the element-walk path). The default
    // switch branch saves/resets this around each component's walk to make it a per-subtree signal.
    [ThreadStatic] private static bool _sawNestedComponent;

    private static readonly HashSet<string> _shellTags = new(StringComparer.Ordinal)
    {
        "html",
        "head",
        "body",
        "title",
        "meta",
        "link",
        "script",
        "style",
        "base"
    };

    /// <summary>
    ///     Append <paramref name="value" /> to <paramref name="sb" /> HTML-encoded.
    ///     Fast path: when every char is in the safe-ASCII set the
    ///     <see cref="HtmlEncoder.Default" /> output is byte-identical to the input,
    ///     so we skip the encoder call (and its per-call string allocation) entirely.
    ///     Anything outside the safe set — including '+', '[', ']', '{', '}', ';',
    ///     non-ASCII — falls through to the encoder. Output matches the prior
    ///     <c>sb.Append(HtmlEncoder.Default.Encode(value))</c> sequence exactly.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AppendEncoded(StringBuilder sb, string value)
    {
        var unsafeAt = value.AsSpan().IndexOfAnyExcept(SafeAsciiForHtml);
        if (unsafeAt < 0)
        {
            sb.Append(value);
            return;
        }

        AppendEncodedFrom(sb, value, unsafeAt);
    }

    /// <inheritdoc cref="AppendEncoded(StringBuilder, string)" />
    internal static void AppendEncoded(StringBuilder sb, ReadOnlySpan<char> value)
    {
        var unsafeAt = value.IndexOfAnyExcept(SafeAsciiForHtml);
        if (unsafeAt < 0)
        {
            sb.Append(value);
            return;
        }

        AppendEncodedFrom(sb, value, unsafeAt);
    }

    // The encoder leaves the safe prefix alone, so it goes in verbatim; the rest is encoded through a stack
    // chunk rather than HtmlEncoder.Encode(string), which allocates the encoded string on every render of
    // any value holding ';', '\'', '&' or a non-ASCII letter. 256 chars always fit one escape (at most 10).
    private static void AppendEncodedFrom(StringBuilder sb, ReadOnlySpan<char> value, int unsafeAt)
    {
        sb.Append(value[..unsafeAt]);
        var rest = value[unsafeAt..];
        Span<char> chunk = stackalloc char[256];
        while (true)
        {
            var status = HtmlEncoder.Default.Encode(rest, chunk, out var consumed, out var written);
            sb.Append(chunk[..written]);
            if (status != OperationStatus.DestinationTooSmall)
            {
                return;
            }

            rest = rest[consumed..];
        }
    }

    /// <summary>
    ///     Replay a clean component's retained <see cref="LeanFrame" /> subtree (Phase B): re-emit its
    ///     HTML byte-for-byte identical to the original <see cref="Serialize(Component, StringBuilder)" />
    ///     walk AND re-write the full <see cref="RenderFrame" /> stream (with fresh HTML offsets) into
    ///     <paramref name="writer" />, in a single pass — so a component that did not change re-emits from
    ///     a compact frame span instead of re-walking (and thus retaining) its Element object graph.
    ///     <para>
    ///         The span must be a well-formed subtree: it starts at a DOM-structural frame (Element /
    ///         Text / Raw / Doctype) and each Element frame's <see cref="LeanFrame.SubtreeLength" /> stays
    ///         within the span. Attribute frames are the leading children of their Element (as
    ///         <c>WriteAttributes</c> runs before children), consumed by the Element case, never at top
    ///         level. The span must NOT contain the shell tags (<c>head</c>/<c>body</c>) whose sentinel /
    ///         runtime script are appended without frames — those live only in the always-dirty root and
    ///         are never cached.
    ///     </para>
    /// </summary>
    internal static void ReplayLeanFrames(ReadOnlySpan<LeanFrame> frames, StringBuilder sb, FrameWriter writer)
    {
        var html = HtmlWriter.Over(sb);
        try
        {
            ReplayLeanFrames(frames, html, writer);
        }
        finally
        {
            html.Release();
        }
    }

    /// <inheritdoc cref="ReplayLeanFrames(ReadOnlySpan{LeanFrame}, StringBuilder, FrameWriter)" />
    internal static void ReplayLeanFrames(ReadOnlySpan<LeanFrame> frames, HtmlWriter html, FrameWriter writer)
    {
        var i = 0;
        while (i < frames.Length)
        {
            i = ReplayFrame(frames, i, html, writer);
        }
    }

    private static int ReplayFrame(ReadOnlySpan<LeanFrame> frames, int i, HtmlWriter html, FrameWriter writer)
    {
        ref readonly var f = ref frames[i];
        switch (f.Kind)
        {
            case RenderFrameKind.Text:
            {
                // Text frames store the raw (un-encoded) value; re-encode on emit exactly as Serialize
                // did. Adjacent text was coalesced into one frame at capture, and HTML encoding is
                // per-char so the coalesced encode is byte-identical to the piecewise one.
                var start = html.Length;
                html.AppendEncoded(f.Name ?? string.Empty);
                writer.Text(f.Name, start, html.Length);
                return i + 1;
            }

            case RenderFrameKind.Raw:
            {
                var start = html.Length;
                html.Append(f.Name);
                writer.Raw(f.Name, start, html.Length);
                return i + 1;
            }

            case RenderFrameKind.Doctype:
            {
                var start = html.Length;
                html.Append("<!DOCTYPE html>");
                writer.Doctype(start, html.Length);
                return i + 1;
            }

            case RenderFrameKind.Element:
                return ReplayElement(frames, i, html, writer);

            default:
                // Attribute at top level (shouldn't happen for a well-formed subtree) or a Component
                // marker (never emitted into the stream). Skip defensively.
                return i + 1;
        }
    }

    private static int ReplayElement(ReadOnlySpan<LeanFrame> frames, int i, HtmlWriter html, FrameWriter writer)
    {
        ref readonly var f = ref frames[i];
        var end = i + f.SubtreeLength;
        var start = html.Length;
        var frameIdx = writer.OpenElement(f.Name!, f.Value, f.SelfClosing, start, f.Opaque);
        html.Append('<').Append(f.Name);

        // Leading Attribute frames = this element's attributes, in emit order.
        var j = ReplayAttributes(frames, i + 1, end, html, writer);

        // Opaque-subtree boundary marker, in the same position Serialize writes it. Like the scoped-CSS
        // marker below it rides the frame rather than an Attribute frame, so replay has to
        // re-emit it explicitly — and it must, because this HTML is what the full-document
        // morph reconciles against. Dropping it here loses the boundary for exactly the
        // subtrees the retained cache is best at holding: the clean, unchanging ones.
        if (f.Opaque)
        {
            html.Append(" data-rask-opaque");
        }

        // Scoped-CSS marker rides the Element frame's Value (Serialize appends it after the
        // real attributes and before '>' / ' />'), not an Attribute frame.
        if (f.Value is not null)
        {
            html.Append(" data-").Append(f.Value);
        }

        if (f.SelfClosing)
        {
            html.Append(" />");
            writer.CloseElement(frameIdx, html.Length);
            return end;
        }

        html.Append('>');
        while (j < end)
        {
            j = ReplayFrame(frames, j, html, writer);
        }

        html.Append("</").Append(f.Name).Append('>');
        writer.CloseElement(frameIdx, html.Length);
        return end;
    }

    // Replays the attribute frames from `j` on; returns the index of the first frame that is not one.
    private static int ReplayAttributes(ReadOnlySpan<LeanFrame> frames, int j, int end, HtmlWriter html, FrameWriter writer)
    {
        while (j < end && frames[j].Kind == RenderFrameKind.Attribute)
        {
            ref readonly var a = ref frames[j];
            html.Append(' ').Append(a.Name);
            if (a.Value is not null)
            {
                html.Append("=\"");
                html.AppendEncoded(a.Value);
                html.Append('"');
            }

            writer.Attribute(a.Name!, a.Value);
            j++;
        }

        return j;
    }

    public static void Serialize(Component? component, StringBuilder sb)
    {
        var html = HtmlWriter.Over(sb);
        try
        {
            Serialize(component, html);
        }
        finally
        {
            html.Release();
        }
    }

    public static void Serialize(Component? component, HtmlWriter html)
    {
        // A null component means "render nothing" — Render()/RenderForLive() return Component? and
        // yield null for the nothing-render case (formerly an empty Fragment). Emit nothing.
        if (component is null)
        {
            return;
        }

        // FrameSinkScope.Current is the ambient frame writer set by the caller when it
        // wants a parallel RenderFrame[] alongside the HTML output (Phase 1 diff codec).
        // Reading it once per call and threading it through avoids the ThreadStatic
        // re-read inside every branch; keep the variable in a register hot.
        var frames = FrameSinkScope.Current;

        switch (component)
        {
            case Text t:
                SerializeText(t, html, frames);
                break;

            case Raw r:
            {
                var rawStart = html.Length;
                html.Append(r.Value);
                frames?.Raw(r.Value, rawStart, html.Length);
                break;
            }

            case DoctypeComponent:
            {
                var doctypeStart = html.Length;
                html.Append("<!DOCTYPE html>");
                frames?.Doctype(doctypeStart, html.Length);
                break;
            }

            case Fragment fragment:
                SerializeFragment(fragment, html);
                break;

            case ErrorBoundary boundary:
                SerializeErrorBoundary(boundary, html);
                break;

            case Context context:
                SerializeContext(context, html);
                break;

            case { TagNameInternal: { } tagName } el:
                SerializeElement(el, tagName, html, frames);
                break;

            case Cached cached:
                SerializeCached(cached, html, frames);
                break;

            default:
                SerializeComponent(component, html, frames);
                break;
        }
    }

    private static void SerializeText(Text text, HtmlWriter html, FrameWriter? frames)
    {
        var textStart = html.Length;
        html.AppendEncoded(text.Value ?? string.Empty);
        frames?.Text(text.Value, textStart, html.Length);

        // `Text["hi"]` hands its words over as children, the way every other tag in a chain takes them.
        // They used to be dropped here, so that spelling rendered nothing at all, for ever.
        if (text.Children is { } words)
        {
            SerializeChildren(words as Component?[], words, html);
        }
    }

    private static void SerializeChildren(Component?[]? array, IEnumerable<Component?>? children, HtmlWriter html)
    {
        if (array is not null)
        {
            for (var i = 0; i < array.Length; i++)
            {
                Serialize(array[i], html);
            }
        }
        else if (children is not null)
        {
            foreach (var child in children)
            {
                Serialize(child, html);
            }
        }
    }

    private static void SerializeFragment(Fragment fragment, HtmlWriter html)
    {
        if (fragment.KeyString is not { } key)
        {
            SerializeChildren(fragment.ChildrenArray, fragment.Children, html);
            return;
        }

        // A keyed Fragment forwards its Key onto the first element each child renders (Consume in WriteAttributes claims it
        // once): the first takes the key itself, the ones after it a key made of it, so the children come and go together.
        var live = LiveRenderContext.CurrentSync;
        var outside = live?.EnterItem(key) ?? default;
        try
        {
            var at = 0;
            foreach (var child in fragment.Children ?? [])
            {
                KeyForwardScope.Arm(at == 0 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}~{at}"));
                Serialize(child, html);
                at++;
            }
        }
        finally
        {
            KeyForwardScope.Clear();
            live?.LeaveItem(outside);
        }
    }

    private static void SerializeContext(Context context, HtmlWriter html)
    {
        // Transparent like Fragment: push the provided value onto the ambient stack for
        // the duration of the children walk, so any descendant's Render() (which runs
        // inside this synchronous walk) resolves it via Context.Get<T>(). A keyed
        // provider forwards its Key onto the first element its children render.
        var ctxKey = context.KeyString;
        var live = ctxKey is null ? null : LiveRenderContext.CurrentSync;
        var outside = default(HandlerItem);
        if (ctxKey is not null)
        {
            KeyForwardScope.Arm(ctxKey);
            outside = live?.EnterItem(ctxKey) ?? default;
        }

        using (ContextStack.Push(context.ValueType, context.Name, context.Value))
        {
            // After the push, so the devtools find the entry this provider just became; read only in a live render,
            // where there is a component whose markup holds it.
            if (RaskDevToolsHook.Active is { } contextDevTools && LiveRenderContext.CurrentSync is { } contextLive)
            {
                contextDevTools.ContextProvided(context, contextLive.WalkParent);
            }

            try
            {
                SerializeChildren(context.ChildrenArray, context.Children, html);
            }
            finally
            {
                if (ctxKey is not null)
                {
                    KeyForwardScope.Clear();
                    live?.LeaveItem(outside);
                }
            }
        }
    }

    // A keyed element is an item: every handler on it and inside it is that item's (HandlerItem), so a press from an
    // older page reaches the same item's handler or nothing.
    private static void SerializeElement(Component el, string tagName, HtmlWriter html, FrameWriter? frames)
    {
        var live = LiveRenderContext.CurrentSync;
        if (el.Key is not { } key || live is null)
        {
            SerializeElementIn(el, tagName, html, frames, live);
            return;
        }

        var outside = live.EnterItem(key);
        try
        {
            SerializeElementIn(el, tagName, html, frames, live);
        }
        finally
        {
            live.LeaveItem(outside);
        }
    }

    private static void SerializeElementIn(
        Component el, string tagName, HtmlWriter html, FrameWriter? frames, LiveRenderContext? live)
    {
        var scopeId = live?.CurrentScopeId;
        var isShell = _shellTags.Contains(tagName);
        var elementStart = html.Length;
        var opaque = el.OpaqueSubtreeInternal;
        var elementFrameIdx = frames?.OpenElement(tagName,
            scopeId is not null && !isShell ? scopeId : null,
            el.SelfClosingInternal,
            elementStart,
            opaque) ?? -1;

        html.Append('<').Append(tagName);
        WriteElementAttributes(el, html, live);

        AppendFrameworkMarkers(html, opaque, isShell ? null : scopeId);

        if (el.SelfClosingInternal)
        {
            html.Append(" />");
            frames?.CloseElement(elementFrameIdx, html.Length);
            return;
        }

        html.Append('>');
        if (isShell && live is not null && string.Equals(tagName, "html", StringComparison.Ordinal))
        {
            live.BodyWritten = false;
        }

        SerializeElementChildrenIn(el, opaque, live, html);

        if (live is not null && string.Equals(tagName, "head", StringComparison.Ordinal))
        {
            AppendHeadAssets(live, html);
        }

        if (isShell && live is not null)
        {
            CloseShellElement(tagName, live, html);
        }

        html.Append("</").Append(tagName).Append('>');
        CloseElementFrame(frames, elementFrameIdx, tagName, opaque, html.Length);

        // A component that renders as an element of its own is still a component: the
        // devtools' tree lists it like one. The type test comes first, so every HTML element — all of them
        // Element — pays one type check and never reads the hook.
        if (el is not Element && RaskDevToolsHook.Active is { } elementDevTools)
        {
            elementDevTools.ComponentWalked(
                el, live?.WalkParent, 0, elementFrameIdx, frames?.Count ?? -1);
        }
    }

    // A form control drawn disabled registers its handlers refused (#1273, DisabledWalk.Refuses): armed for its
    // own attributes only, so what its children register is theirs.
    private static void WriteElementAttributes(Component el, HtmlWriter html, LiveRenderContext? live)
    {
        if (live is null || !DisabledWalk.Refuses(live, el, out var before))
        {
            html.WriteAttributes(el);
            return;
        }

        try
        {
            html.WriteAttributes(el);
        }
        finally
        {
            DisabledWalk.Disarm(before);
        }
    }

    // The element's children, inside its own scope and, for a disabled fieldset or its first legend, inside what that
    // makes of the controls in them (DisabledWalk.Enter).
    private static void SerializeElementChildrenIn(Component el, bool opaque, LiveRenderContext? live, HtmlWriter html)
    {
        var fieldset = live is null ? default : DisabledWalk.Enter(live, el);
        try
        {
            using (el.EnterChildrenScopeInternal())
            {
                SerializeElementChildren(el, opaque, live, html);
                if (el.AfterChildrenInternal is { } last)
                {
                    Serialize(last, html);
                }
            }
        }
        finally
        {
            DisabledWalk.Leave(fieldset);
        }
    }

    // A table's rows written straight under it sit in the body the browser's parser adds, so its frames say so too.
    private static void CloseElementFrame(FrameWriter? frames, int frameIdx, string tagName, bool opaque, int htmlEnd)
    {
        if (frames is null)
        {
            return;
        }

        if (!opaque && string.Equals(tagName, "table", StringComparison.Ordinal))
        {
            frames.ImplyTableBodies(frameIdx);
        }

        frames.CloseElement(frameIdx, htmlEnd);
    }

    // Framework-emitted, so it sits with data-{scopeId} after the component's own
    // attributes rather than in the documented user-attribute order. The frame flag
    // is what the diff reads; this is what the client morph reads, and the full-HTML
    // fallback is a separate path to the same DOM — both need telling.
    private static void AppendFrameworkMarkers(HtmlWriter html, bool opaque, string? scopeId)
    {
        if (opaque)
        {
            html.Append(" data-rask-opaque");
        }

        if (scopeId is not null)
        {
            html.Append(" data-").Append(scopeId);
        }
    }

    private static void SerializeElementChildren(Component el, bool opaque, LiveRenderContext? live, HtmlWriter html)
    {
        // The ChildrenArray fast path SKIPS RenderChildren(), so a component that rewrites
        // its own children (wrapping them into slot templates, say) would be silently
        // ignored for the common case — the indexer produces exactly this array. Opaque
        // components take the virtual walk instead; `opaque` was already read above, so
        // nothing new is computed on the hot path and every other component is unaffected.
        if (!opaque && el.ChildrenArray is { } childArray)
        {
            // Index walk over the backing Component[] — no enumerator allocation.
            for (var i = 0; i < childArray.Length; i++)
            {
                Serialize(childArray[i], html);
            }
        }
        else
        {
            // Materialised BEFORE anything is written, then committed, then walked.
            //
            // A children-function (a form's `r => [ … ]`) builds its chains HERE, in
            // the serializer, long after the owning component's Render() returned — so those
            // entries never reached RenderForLive's commit point. Walking one straight away
            // reaches its render cache with PropsDirty unset and serves the subtree from
            // before the argument changed (#1050).
            //
            // The owner is CurrentParent rather than `el`: an element pushes no parent scope,
            // so entries built inside its children attribute to the enclosing COMPONENT.
            var positionsBefore = live?.WalkParentChildPositions ?? 0;
            var built = el.RenderChildrenInternal();
            var children = built as IReadOnlyList<Component?> ?? [.. built];

            // Materialising first is what makes the commit meaningful: a `yield` body would
            // otherwise build each entry as the walk reached it, one child too late.
            live?.CommitPendingEntryChildren();
            live?.NoteEntriesBuiltDuringWalk(positionsBefore);

            for (var i = 0; i < children.Count; i++)
            {
                Serialize(children[i], html);
            }
        }
    }

    // The <head> element is framework-managed: emit the head-asset sentinel
    // here so user-declared Head contributions (collected during the render
    // walk) splice in via HeadAssetRegistry.ApplyTo, alongside scoped-css
    // and scoped-js framework markers. Children passed to Head() (if any
    // slip past the RASK019 analyzer) render first; the sentinel follows.
    private static void AppendHeadAssets(LiveRenderContext live, HtmlWriter html)
    {
        // Record where the sentinel lands so RenderAsLiveRoot splices the head-asset
        // block in place (HtmlWriter.Replace) without re-scanning the whole page for
        // the sentinel. The sentinel is byte-stable, so its start offset is all the
        // splice needs. Record only the FIRST head — the framework shell renders exactly
        // one <head> (RASK019/021), but a stray nested <head> from a component that
        // slipped the analyzer would emit a second sentinel; first-wins matches the
        // previous html.IndexOf(Sentinel) behaviour (splice the shell head, leave any
        // duplicate sentinel as a literal) rather than mis-splicing the stray one.
        if (live.HeadSentinelIndex < 0)
        {
            live.HeadSentinelIndex = html.Length;
        }

        html.Append(HeadAssetRegistry.Sentinel);

        // Host-registered head markup (e.g. the Server PWA <link rel="manifest"> +
        // <meta name="theme-color">), emitted as real HTML so no post-boot JS injection is
        // needed. Serialized inline on every render and kept byte-stable, so — like the body
        // runtime <script> — it survives server live-updates and costs the diff codec nothing.
        // No provider registered (the default, and on WASM) → nothing extra is emitted.
        //
        // Bracketed by the slot depth: this chain runs during SERIALIZATION, so the entry
        // slot it pushes is attributed to whichever component is on the parent stack — a
        // component whose Render() returned long ago and whose drain has therefore already
        // happened. Nothing would ever pop it. See BuilderRuntime.DrainSlotsAbove.
        // try/finally, not a straight-line call: a contribution that throws mid-serialize
        // would otherwise skip the drain and leak the very thing this bracket exists to
        // stop — once per fault, on a thread that outlives the request. Component does the
        // same for its own drain, in a catch before it rethrows.
        var headSlotDepth = BuilderRuntime.SlotDepth;
        try
        {
            if (live.Services?.GetService<IRaskHeadContribution>()?.Render() is { } headExtra)
            {
                // BEFORE serializing, not after — this is the reset the enclosing Render()
                // would have run, and Component runs it before the serializer walks the
                // child. Draining afterwards would write the PREVIOUS render's value for
                // any prop this chain did not name (a contribution that conditionally
                // sets .Content(...) would emit the stale one for a render), and on the
                // server that stale byte is diffed and pushed.
                BuilderRuntime.DrainSlotsAbove(headSlotDepth);
                Serialize(headExtra, html);
            }
        }
        finally
        {
            // Anything the walk itself left behind — and the whole bracket if Render() or
            // Serialize threw, which is host-supplied code and can.
            BuilderRuntime.DrainSlotsAbove(headSlotDepth);
        }
    }

    // The runtime <script> goes in at </body>; a live document that reaches </html> without having written a
    // body has nowhere for it (or for the session id), so it says so rather than painting a page that never
    // connects (#1234). Only where a runtime is registered: without one nothing was going to connect anyway.
    private static void CloseShellElement(string tagName, LiveRenderContext live, HtmlWriter html)
    {
        if (string.Equals(tagName, "body", StringComparison.Ordinal))
        {
            live.BodyWritten = true;
            if (live.Services?.GetService<IRaskRuntimeScript>() is { } runtime)
            {
                AppendRuntimeScript(runtime, html);
            }
        }
        else if (string.Equals(tagName, "html", StringComparison.Ordinal)
                 && !live.BodyWritten
                 && live.Services?.GetService<IRaskRuntimeScript>() is not null)
        {
            ShellBodyRepair.ReportNoBodyWritten();
        }
    }

    // The <body> element is framework-managed for the live runtime <script>:
    // resolve the host-registered IRaskRuntimeScript and emit its tag as the
    // last body child, so nothing in the tree has to place it.
    // Serialized inline (not via a post-process sentinel) so the script is
    // present and byte-stable on EVERY render — server live-updates re-serialize
    // and re-extract <body> without re-running RenderAsLiveRoot's post-processing,
    // so a sentinel would drop the script on the first update. Stable bytes also
    // mean the diff codec never emits ops for it. On WASM no provider is
    // registered (the runtime boots from the page shell), so nothing is injected.
    //
    // Slot-depth bracketed for the same reason as the head contribution (AppendHeadAssets): built during
    // serialization, so its entry slot has no enclosing Render() to drain it and would sit
    // on this thread's slot stack holding the page — and the whole live session — for ever.
    private static void AppendRuntimeScript(IRaskRuntimeScript runtime, HtmlWriter html)
    {
        // try/finally for the same reason as the head bracket: a fault must not be able to skip the drain.
        var runtimeSlotDepth = BuilderRuntime.SlotDepth;
        try
        {
            if (runtime.Render() is { } runtimeScript)
            {
                // Before the walk, for the reason spelled out on the head bracket.
                BuilderRuntime.DrainSlotsAbove(runtimeSlotDepth);
                Serialize(runtimeScript, html);
            }
        }
        finally
        {
            BuilderRuntime.DrainSlotsAbove(runtimeSlotDepth);
        }
    }

    private static void SerializeComponent(Component component, HtmlWriter html, FrameWriter? frames)
    {
        // Push the parent scope for the entire duration of serialising this user
        // component — including the walk of its rendered subtree. That way
        // factories called from inside its Render AND handlers registered on
        // elements deep in its rendered tree both attribute back to this component.
        var liveCtx = LiveRenderContext.CurrentSync;
        if (liveCtx is not null)
        {
            AttachToLiveTree(component, liveCtx);
        }

        // Phase B: replay a cached clean subtree straight from its retained frame span instead
        // of re-walking (and thus retaining) its Element object graph. Only clean, pure-element,
        // handler-free subtrees were cached (see Component.TryCacheCleanSubtree); a dirty or
        // ineligible component returns false here and falls through to the walk below, which
        // re-renders it and may re-cache. A replayed component is itself a nested user component
        // for its parent, so flag that.
        var replayFrameStart = frames?.Count ?? -1;
        if (frames is not null && component.TryReplayCleanSubtree(html, frames, liveCtx))
        {
            // A replay appends the cached subtree at the writer's end, so the count before and after
            // brackets exactly what this component contributed to the frame stream.
            RaskDevToolsHook.Active?.ComponentReplayed(component, liveCtx?.WalkParent, replayFrameStart, frames.Count);
            _sawNestedComponent = true;
            return;
        }

        // User components are transparent in the frame stream — their rendered
        // body's elements/text emit at the surrounding DOM level. That keeps the
        // diff codec's path computation a simple count over DOM-structural frames
        // without a Component-as-wrapper case.
        //
        // Track whether THIS component's subtree contains any nested user component: reset the
        // ambient flag, walk, then read it back. A pure-element subtree (flag still false) is
        // safe to cache and replay; one with a nested component is not (the nested one could go
        // dirty on a later render and replaying the parent's frames would skip it). The flag is
        // re-asserted to true after the walk so an ENCLOSING component still sees us as nested.
        _sawNestedComponent = false;
        var frameStart = frames?.Count ?? -1;

        // Read the ambient forwarded key BEFORE the walk: if this component has no Key of its
        // own, its first element will Consume() an ancestor's pending key and bake it into the
        // frames we are about to capture. Reading it afterwards is too late — it has been
        // consumed — and the snapshot needs to know which identity it was captured under.
        var forwardedKeyAtCapture = KeyForwardScope.Peek();

        WalkComponent(component, html, frames, liveCtx, frameStart);

        var hadNested = _sawNestedComponent;
        if (frames is not null && frameStart >= 0)
        {
            component.TryCacheCleanSubtree(
                frames, frameStart, hadNested, forwardedKeyAtCapture, liveCtx);
        }

        // Mark that our parent's subtree now contains a user component (us).
        _sawNestedComponent = true;
    }

    // A cached fragment is walked like any component, inside a bracket that sees what its walk wrote and what it
    // started: on a miss, that markup is what it stores once the work has settled. Only a live render stores — a
    // render without one writes no handler markers, so the refusal could not see what it would be keeping.
    private static void SerializeCached(Cached cached, HtmlWriter html, FrameWriter? frames)
    {
        var live = LiveRenderContext.CurrentSync;
        if (live is null || !cached.Capturing)
        {
            SerializeComponent(cached, html, frames);
            return;
        }

        var start = html.Length;
        var heads = live.HeadAssets.Contributions;
        Cached.EnterWalk(cached);
        try
        {
            SerializeComponent(cached, html, frames);
        }
        finally
        {
            Cached.LeaveWalk(cached);
        }

        cached.Captured(html.Slice(start, html.Length), live.HeadAssets.Contributions != heads);
    }

    private static void AttachToLiveTree(Component component, LiveRenderContext liveCtx)
    {
        // Stamp the nearest enclosing boundary on first traversal so async
        // lifecycle and event-handler catch sites can find it later.
        component.Boundary ??= liveCtx.CurrentBoundary;

        Forms.ReaderEdits.HoldIfWritten(component, liveCtx);

        // A component no chain entry registered — one the app built itself, a plugin or a type chosen at
        // runtime — reaches the walk with its lifecycle never started. Adopt it here, so it gets Mount,
        // Unmount and a handle to re-render through like any other — and adopt it again on every later
        // walk, because its parent rebuilds its child map each render and nothing else will put it back.
        // Every chain-built child was registered and started at its parent's commit point, so for them
        // this is one field read and nothing else.
        if (component.NeedsWalkAdoptionInternal)
        {
            liveCtx.AdoptUnregistered(component);
        }

        if (FaultedLoads.Any)
        {
            component.LoadAgainOnceRecovered();
        }

        // A hook of it that faulted before the walk got here is thrown now, to the boundary just stamped.
        component.MetByTheWalk();
    }

    // Read once: the devtools see the whole component, render AND subtree walk, as one span. The parent is
    // read here, before this component becomes the parent of everything under it.
    private static void WalkComponent(
        Component component, HtmlWriter html, FrameWriter? frames, LiveRenderContext? liveCtx, int frameStart)
    {
        var devTools = RaskDevToolsHook.Active;
        var devToolsParent = devTools is null ? null : liveCtx?.WalkParent;

        using (LiveRenderContext.PushScopeOrNone(liveCtx, component))
        using (LiveRenderContext.EnterParentScopeOrNone(liveCtx, component))
        using (component.EnterChildrenScopeInternal())
        {
            // Component-level Key: a transparent user component
            // emits no tag, so forward its Key onto the first element of its rendered
            // body (the component's root element), which Consumes it in WriteAttributes.
            // Only the first element claims it; Clear in finally stops it leaking to a
            // following sibling when the body renders no element at all.
            var fwdKey = component.KeyString;
            if (fwdKey is not null)
            {
                KeyForwardScope.Arm(fwdKey);
            }

            var devToolsStart = devTools is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();

            try
            {
                var rendered = component.RenderForLive();

                // Collect this component's Head contribution — produced by the render that just
                // ran (Component.RenderForLive), which is what owns anything it built, and read
                // back here rather than re-evaluated. Still before its subtree is walked, so the
                // registry keeps walk order: an ancestor's head precedes every descendant's. The
                // registry is consumed once at the end of RenderAsLiveRoot when it replaces the
                // RaskHeadAssets sentinel — components that go away on the next render just stop
                // contributing and their head tags fall out naturally.
                if (liveCtx is not null && component.CachedHeadInternal is { } head)
                {
                    liveCtx.HeadAssets.Add(head);
                }

                Serialize(rendered, html);

                devTools?.ComponentWalked(component, devToolsParent, devToolsStart, frameStart, frames?.Count ?? -1);
            }
            catch (Exception ex) when (devTools is not null && devTools.ObserveThrow(component, ex))
            {
                // Unreachable: ObserveThrow always answers false, so the filter only looks. The
                // exception keeps travelling to the boundary that owns it, with its stack intact.
                throw;
            }
            finally
            {
                if (fwdKey is not null)
                {
                    KeyForwardScope.Clear();
                }
            }
        }
    }

    /// <summary>
    ///     Tells the component whose subtree is being walked that the walk did work the clean-subtree
    ///     cache cannot replay, exactly as a nested user component does.
    /// </summary>
    /// <remarks>
    ///     A replay re-emits the cached component's frames and re-registers only the handler run on ITS
    ///     OWN slots. Anything a walk does on behalf of another component — a head asset another
    ///     component contributes —
    ///     would be skipped, so the enclosing subtree must stay on the walk path. Cheap by construction:
    ///     only those callers pay, never the per-element walk.
    /// </remarks>
    internal static void MarkNestedComponent() => _sawNestedComponent = true;

    private static void SerializeErrorBoundary(ErrorBoundary boundary, HtmlWriter html)
    {
        var live = LiveRenderContext.CurrentSync;
        using (LiveRenderContext.PushScopeOrNone(live, boundary))
        using (LiveRenderContext.EnterParentScopeOrNone(live, boundary))
        using (LiveRenderContext.PushBoundaryOrNone(live, boundary))
        {
            var saved = html.Length;
            var route = live?.Route;
            try
            {
                Serialize(boundary.RenderForLive(), html);
            }
            catch (Exception ex) when (boundary.Error is null)
            {
                // Rewind anything the failing subtree wrote so the fallback replaces it
                // cleanly. The guard prevents recursive catching of a fallback that itself
                // throws — that escape bubbles to the next outer boundary instead.
                html.Length = saved;

                // The route the failed walk published goes with it. A page that threw NotFound as it rendered is
                // answered by the app's not-found page, drawn by a Router that is the first of this walk again: left
                // as the failed walk set it, the Router would take itself for one inside a page, draw the page that
                // threw, and the exception would leave the boundary (a 404 with no page).
                if (live is not null)
                {
                    live.Route = route;
                }

                boundary.Trip(ex, HeldHookFault.SourceOf(ex));
                Serialize(boundary.RenderForLive(), html);
            }
        }

        // Mark that our parent's subtree now contains a nested component, exactly as the user-component
        // arm does — an ErrorBoundary IS one, and both reasons that flag exists apply to it:
        //
        //  * It re-renders independently. Trip() swaps the body for the fallback without dirtying the
        //    enclosing component, so replaying that component's frames would re-emit the subtree that
        //    just threw.
        //  * It becomes CurrentParent while its children serialize, so handlers the enclosing component
        //    wrote and passed through as children take slots on the BOUNDARY. The enclosing component's
        //    capture reads only its own slots, so replaying it would drop those registrations from the
        //    freshly-cleared map and leave the buttons dead.
        _sawNestedComponent = true;
    }
}
