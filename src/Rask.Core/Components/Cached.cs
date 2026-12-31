using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Caching;
using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     A part of a page drawn once and handed to later visitors as it is: the summary that takes five queries and changes twice a day.
/// </summary>
/// <remarks>
///     <para>
///         What is inside is mounted only when there is no kept copy, so its queries do not run either. Each tenant, each user and each
///         language has a copy of its own by itself.
///     </para>
///     <list type="table">
///         <listheader><term>Step</term><description>What it says</description></listheader>
///         <item><term><c>.For(10.Minutes)</c></term><description>how long; five minutes when nothing is said</description></item>
///         <item><term><c>.Sliding(2.Minutes)</c></term><description>or this long without a reader, whichever comes first</description></item>
///         <item><term><c>.VaryBy(product.Id)</c></term><description>a copy for each value</description></item>
///         <item><term><c>.VaryByQuery("page")</c>, <c>.VaryByRoute()</c></term><description>a copy for each address</description></item>
///         <item><term><c>.AcrossUsers()</c></term><description>one copy for every user of a tenant, when it says nothing of who is looking</description></item>
///         <item><term><c>.Tags("catalog")</c></term><description>a name to forget several by</description></item>
///     </list>
///     <para>
///         A kept copy is markup alone. A button with a handler or a bound input inside is refused, as nothing would answer it. A cache for
///         values is <see href="https://rask.sh/docs/guides/cache/">Cache</see>.
///     </para>
///     <para>
///         When it is unknown who is looking, the part is drawn and not kept. With <c>AddHybridCache()</c> several servers share one
///         store.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing the data and leaving the copy. Forget it in the same step, by its name or its tag.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Report : Component
/// {
///     protected override Component? Render() =>
///         Cached.Name("sales").For(10.Minutes).Tags("catalog")[SalesSummary];
/// }
///
/// public sealed partial class SalesSummary : Component
/// {
///     private int _orders;
///
///     protected override async Task OnMount() => _orders = await Task.FromResult(42);
///
///     protected override Component? Render() => P[$"{_orders} orders this week"];
/// }
///     ]]></code>
///     <para>After a write that changes it:</para>
///     <code><![CDATA[
/// await CachedFragments.Forget("catalog");
///     ]]></code>
/// </example>
/// <example>
///     <para>Drawn again only when its time is over:</para>
///     <code source="CachedReportDemo.cs">// CachedReportDemo.cs, running at https://rask.sh/docs/guides/cached-fragments/</code>
/// </example>
/// <page address="cached-fragments" title="Cached parts of a page" group="Frontend" order="15" steps="none" search="Fragment caching in C#: draw once, serve to many" />
public sealed class Cached : Component, ICarriesHandSteps
{
    private CachedDraw _draw;
    private string? _key;
    private Raw? _stored;
    private IFragmentStore? _store;
    private bool _lookedOnce;
    private bool _kept;
    private int _startedThisWalk;

    // Whether a paint was still running when its walk opened: a component that walk served from the render cache
    // could still have written its placeholder, even if the paint lands before the walk closes.
    private bool _paintingAtEntry;

    // The paints of the work started under it, asked whether they are done rather than counted down by a continuation
    // of their own: the wave loop's continuation on the same task can run first and render again. Written by its
    // walks, which never run two at a time; a paint itself completes on whichever thread finished the hook, so it
    // is asked both when a walk opens and when it closes.
    private List<Task>? _painting;

    // The lookup that had not landed when the page was built: the first render waits for it, as for any hook.
    private Task? _lookup;

    // The fragments whose walk is running on this thread, innermost first: work a component under one starts
    // is work that fragment, and every fragment around it, must wait for before storing anything.
    [ThreadStatic] private static Cached? _walking;
    private Cached? _outer;

    /// <summary>What it is stored under: one name per fragment, shared by every request that draws it.</summary>
    public required string Name { get; set; }

    /// <summary>How long it is kept after it is drawn: <c>.For(10.Minutes)</c>. Five minutes by default (<see cref="CachedOptions.DefaultLifetime" />).</summary>
    public TimeSpan? For { get; set; }

    /// <summary>How long it may go unread before it is dropped, within <see cref="For" />: <c>.Sliding(2.Minutes)</c>.</summary>
    public TimeSpan? Sliding { get; set; }

    /// <summary>Query values it varies by: <c>.VaryByQuery("status", "page")</c>.</summary>
    public string[]? VaryByQuery { get; set; }

    /// <summary>Varies by the page's path, and so by every value in its route: <c>.VaryByRoute()</c>.</summary>
#pragma warning disable CA1805 // the initializer is what keeps VaryByRoute an optional chain step (no initializer = required)
    public bool VaryByRoute { get; set; } = false;
#pragma warning restore CA1805

    /// <summary>Request headers it varies by: <c>.VaryByHeader("User-Agent")</c>. Drawn live where there is no request to read — in the browser.</summary>
    public string[]? VaryByHeader { get; set; }

    /// <summary>A value of the app's own it varies by — an id, a version: <c>.VaryBy(product.Id)</c>.</summary>
    public object? VaryBy { get; set; }

    /// <summary>
    ///     One copy for every user of a tenant, rather than one per user: <c>.AcrossUsers()</c>. Only for markup
    ///     that says nothing about who is looking. The tenant is still in the key.
    /// </summary>
#pragma warning disable CA1805 // the initializer is what keeps AcrossUsers an optional chain step (no initializer = required)
    public bool AcrossUsers { get; set; } = false;
#pragma warning restore CA1805

    /// <summary>Tags to forget it by, besides its <see cref="Name" />: <c>.Tags("catalog")</c>, then <c>await CachedFragments.Forget("catalog")</c>.</summary>
    public string[]? Tags { get; set; }

    /// <summary>Transparent: it draws what it wraps, or the markup that stood for it.</summary>
    protected override string? TagName => null;

    // Being walked for the first time with its key decided, which is when its markup is worth keeping.
    internal bool Capturing => _draw == CachedDraw.Live && !_kept;

    /// <summary>What it wraps: drawn and stored on a miss, never mounted on a hit.</summary>
    /// <param name="children">The wrapped components.</param>
    public new Cached this[params Component?[] children]
    {
        get
        {
            Children = children;
            var services = LiveRenderContext.Current?.Services;
            var key = FragmentKeys.For(this, services);
            if (!_lookedOnce || !string.Equals(key, _key, StringComparison.Ordinal))
            {
                Look(key, services);
            }

            // Held even on a miss: what it wraps is mounted by its own walk, where the work it starts is seen.
            Hold(children, _draw != CachedDraw.Uncached);
            return this;
        }
    }

    /// <inheritdoc />
    protected override Task OnMount() => _lookup ?? Task.CompletedTask;

    /// <inheritdoc />
    protected override Component? Render()
    {
        switch (_draw)
        {
            case CachedDraw.Stored:
                return _stored;
            case CachedDraw.Live or CachedDraw.Uncached:
                Hold(Children, held: false);
                return new Fragment { Children = Children ?? [] };
            default:
                return null;
        }
    }

    // A row's key keeps another: what is written in it now is looked up there, under the key it has now. Its properties and its children are there already.
    void ICarriesHandSteps.CarryTo(Component kept)
    {
        if (kept is Cached fragment && _lookedOnce)
        {
            _ = fragment[[.. fragment.Children ?? []]];
        }
    }

    private void Look(string? key, IServiceProvider? services)
    {
        _lookedOnce = true;
        _key = key;
        _kept = false;
        _stored = null;
        _lookup = null;
        MarkDirtyForFrame();

        if (key is null)
        {
            _draw = CachedDraw.Uncached;
            return;
        }

        _store = services?.GetService<IFragmentStore>() ?? MemoryFragmentStore.Shared;
        var found = _store.Get(key);
        if (found.IsCompletedSuccessfully)
        {
            Land(key, found.Result);
            return;
        }

        _draw = CachedDraw.Undecided;
        _lookup = Landing(found, key);
        if (HasInitializedInternal)
        {
            // Already in the page: the hook that waits is this one, run the way a script's callback is, rendering
            // when it lands. Before the mount, OnMount hands the same task to the lifecycle.
            var lookup = _lookup;
            _ = RunFromScriptNow(() => lookup);
        }
    }

    private async Task Landing(ValueTask<string?> found, string key)
    {
        string? html;
        try
        {
            html = await found.ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A cache that cannot be read must never take the page down: the fragment is drawn live.
        catch (Exception)
#pragma warning restore CA1031
        {
            html = null;
        }

        Land(key, html);
    }

    private void Land(string key, string? html)
    {
        if (!string.Equals(key, _key, StringComparison.Ordinal))
        {
            return;
        }

        _draw = html is null ? CachedDraw.Live : CachedDraw.Stored;
        _stored = html is null ? null : new Raw(html);
        MarkDirtyForFrame();
    }

    // What a lazy does to what it wraps: built with the page, mounted only by the walk that draws it.
    private static void Hold(IEnumerable<Component?>? children, bool held)
    {
        if (children is null)
        {
            return;
        }

        foreach (var child in children)
        {
            if (child is null)
            {
                continue;
            }

            child.HoldBackInternal(held);
            Hold(child.Children, held);
        }
    }

    /// <summary>Opens <paramref name="fragment" />'s walk on the thread: work started under it from here on is counted against it.</summary>
    internal static void EnterWalk(Cached fragment)
    {
        fragment._outer = _walking;
        fragment._startedThisWalk = 0;
        fragment._paintingAtEntry = fragment.StillPainting();
        _walking = fragment;
    }

    /// <summary>Closes what <see cref="EnterWalk" /> opened.</summary>
    internal static void LeaveWalk(Cached fragment)
    {
        _walking = fragment._outer;
        fragment._outer = null;
    }

    /// <summary>
    ///     A lifecycle hook under every fragment being walked here started work it has not finished: none of them
    ///     stores its markup until it has, because what they drew is its placeholder.
    /// </summary>
    internal static void NoteWork(Task painted)
    {
        for (var fragment = _walking; fragment is not null; fragment = fragment._outer)
        {
            fragment._startedThisWalk++;
            fragment._painting ??= [];
            fragment._painting.RemoveAll(static work => work.IsCompleted);
            fragment._painting.Add(painted);
        }
    }

    // Done the moment the paint is, however it ended: a faulted hook is its boundary's to report.
    private bool StillPainting()
    {
        if (_painting is null)
        {
            return false;
        }

        foreach (var work in _painting)
        {
            if (!work.IsCompleted)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The markup its walk just wrote. Stored when everything under it has settled, after refusing what static
    ///     markup cannot carry.
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="addedHead">Whether something under it contributed to the page's head.</param>
    internal void Captured(string html, bool addedHead)
    {
        if (!Capturing || _startedThisWalk > 0 || _paintingAtEntry || StillPainting() || _key is not { } key || _store is not { } store)
        {
            return;
        }

        CachedRefusal.ThrowIfLive(Name, html, addedHead);
        _kept = true;

        var options = store.Options;
        var lifetime = new FragmentLifetime(For ?? options.DefaultLifetime, Sliding);
        _ = Keep(store, key, html, lifetime, TagsOf());
    }

    private string[] TagsOf()
    {
        var tags = new string[1 + (Tags?.Length ?? 0)];
        tags[0] = FragmentKeys.Tag(Name);
        for (var i = 1; i < tags.Length; i++)
        {
            tags[i] = FragmentKeys.Tag(Tags![i - 1]);
        }

        return tags;
    }

    // A cache that cannot be written costs the next request a render, never this one its page: nothing is stored.
    private static async Task Keep(IFragmentStore store, string key, string html, FragmentLifetime lifetime, string[] tags) =>
        await store.Set(key, html, lifetime, tags).AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}
