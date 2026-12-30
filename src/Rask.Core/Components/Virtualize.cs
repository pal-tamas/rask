using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Rask.Core.Virtualization;

namespace Rask.Core.Components;

// Hand-written generic entry point for VirtualizeModel — the ONE on the surface, because a chain
// infers its type argument from the step that OPENS it and T here comes from the RENDER delegate.
// Captures T in a closure so the runtime side stays type-erased: no reflection, no DynamicInvoke,
// trim-safe.
//
// The typed call site:
//   Virtualize.Items<Person>(Render: ctx => Div(...)[..ctx.VisibleItems.Select(...)], Items: people)
// becomes a forward to the generated non-generic factory:
//   VirtualizeModel(Items: ..., ItemSize: 32, Body: state => Render(new VirtualizationContext<Person>(state)))
//
// It lives in its OWN class rather than in `Generated` (#684). While it sat in `Generated` it was
// reachable by simple name only because that whole class is globally imported — which is exactly what
// #681's follow-up wants to stop doing. Moving it out as `VirtualizeModel` did not work either: the
// simple name also names the COMPONENT's chain entry, an inherited member beats a `using static`
// import in simple-name lookup, and every call site failed with CS1744 as overload resolution landed
// on the entry. Renaming the method to `Items` is what removes the collision, so this class can be
// static-imported on its own without dragging the factory class along with it.
/// <summary>
///     A list of any length of which only the rows in view are drawn. You draw the box and its rows; this says which ones, and
///     keeps the scrollbar right.
/// </summary>
/// <remarks>
///     <para>
///         Draw the rows between <c>ctx.Above</c> and <c>ctx.Below</c>, each with its index as its key, and give the box a height and
///         <c>ctx.OnScroll</c>. Rows may have any height; <c>ItemSize</c> is a first guess. In a table the two are <c>ctx.AboveRow</c> and
///         <c>ctx.BelowRow</c>.
///     </para>
///     <code source="VirtualizeItemsDemo.cs">https://rask.sh/docs/guides/long-lists/</code>
///     <para><b>Rows read as they are needed</b></para>
///     <para>
///         Give an <c>ItemsProvider</c> in place of the rows. Until a row is there, <c>row.IsPlaceholder</c> is true.
///         <c>InitialTotalCount</c>, a guess, keeps the page from jumping before the first answer.
///     </para>
///     <code><![CDATA[
/// using Rask.Core.Virtualization;
///
/// public sealed partial class Archive : Component
/// {
///     protected override Component? Render() =>
///         Virtualize.Items<string>(
///             ctx => Div.Style("height: 20rem; overflow: auto").OnScroll(ctx.OnScroll)[
///                 ctx.Above,
///                 ctx.VisibleItems.Select(row => P.Key(row.Index)[row.IsPlaceholder ? "…" : row.Value!]),
///                 ctx.Below
///             ],
///             ItemsProvider: Read,
///             InitialTotalCount: 500);
///
///     private static ValueTask<ItemsProviderResult<string>> Read(ItemsProviderRequest asked) =>
///         new(new ItemsProviderResult<string>([.. Enumerable.Range(asked.StartIndex, asked.Count).Select(i => $"Line {i}")], 10_000));
/// }
///     ]]></code>
///     <code source="VirtualizeProviderDemo.cs">https://rask.sh/docs/guides/long-lists/</code>
///     <para><b>A log that follows its end</b></para>
///     <para>
///         <c>Anchor: VirtualAnchor.End</c> opens the list at its last row and stays there as rows are added, until the reader scrolls up.
///         A <c>VirtualScroller</c> in a field scrolls from code: <c>await _scroller.ScrollTo(0)</c>.
///     </para>
///     <code source="VirtualizeLogDemo.cs">https://rask.sh/docs/guides/long-lists/</code>
///     <para><b>Keys</b></para>
///     <para>
///         In any list a <c>Key</c> says which row is which. A row that moves then keeps its focus, what was typed in it and what its
///         components remember, and a row put in between takes nothing from its neighbours.
///     </para>
///     <code source="KeyedListsReorderDemo.cs">https://rask.sh/docs/guides/long-lists/</code>
///     <code source="MasterDetailDemo.cs">https://rask.sh/docs/guides/long-lists/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         A box without a height of its own. It grows with its rows, so all of them are in view. For a hundred rows none of this is
///         needed: draw them.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Numbers : Component
/// {
///     private readonly List<string> _rows = [.. Enumerable.Range(1, 100_000).Select(i => $"Row {i}")];
///
///     protected override Component? Render() =>
///         Virtualize.Items<string>(
///             ctx => Div.Style("height: 20rem; overflow: auto").OnScroll(ctx.OnScroll)[
///                 ctx.Above,
///                 ctx.VisibleItems.Select(row => P.Key(row.Index)[row.Value!]),
///                 ctx.Below
///             ],
///             _rows);
/// }
///     ]]></code>
/// </example>
/// <page address="long-lists" steps="none" title="Long lists" group="Frontend" order="12" search="Long lists in C#: draw only the rows in view" />
public static partial class Virtualize
{
    // Wrapper-cache: dedup erased-provider closures per typed user delegate. Without this,
    // every VirtualizeModel<T> factory call would allocate a fresh `async req => …` wrapper, the
    // generated non-generic factory's per-property reference compare would flag ItemsProvider
    // as changed every render, and VirtualizeModel.Updated would treat that as a data-source
    // swap and reset the cache. ConditionalWeakTable lets the wrapper live exactly as long as
    // the typed delegate the user supplied.
    private static readonly ConditionalWeakTable<Delegate, Delegate> _erasedProviderCache = new();

    /// <summary>
    ///     Renders only the rows near the viewport, so a list of any length costs the same to render.
    ///     This is the typed call site: <c>T</c> is inferred from <paramref name="Items" /> (or from
    ///     <paramref name="ItemsProvider" />), and <paramref name="Render" /> receives a context whose
    ///     visible items are already that type — no cast, no reflection.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="Render">Renders the visible window, given a typed virtualization context.</param>
    /// <param name="Items">
    ///     The full set of rows. For a set too large — or too remote — to hold in memory, supply
    ///     <paramref name="ItemsProvider" /> instead.
    /// </param>
    /// <param name="ItemsProvider">
    ///     Fetches one window of rows on demand. Pass this <b>or</b> <paramref name="Items" />.
    /// </param>
    /// <param name="ItemSize">
    ///     A row's height in pixels. A list drawn between <c>ctx.Above</c> and <c>ctx.Below</c> takes it as the
    ///     starting estimate and measures its rows from then on, so rows of any height scroll true; a list with
    ///     spacers of its own takes every row to be exactly this tall, and a wrong value shows up as drift.
    /// </param>
    /// <param name="OverscanCount">
    ///     How many extra rows to render beyond the viewport, trading a little work for fewer blank
    ///     rows during a fast scroll.
    /// </param>
    /// <param name="InitialClientHeight">
    ///     The viewport height to assume for the first render, before the browser has reported the
    ///     real one.
    /// </param>
    /// <param name="InitialTotalCount">
    ///     The row count to assume before <paramref name="ItemsProvider" /> has reported the real one.
    ///     Left at zero, a provider-backed list renders no rows until the first fetch resolves, so an
    ///     empty box pops into a full table. The rows it produces are ordinary placeholders, and the
    ///     real count replaces the estimate as soon as the provider answers. Ignored when
    ///     <paramref name="Items" /> is used.
    /// </param>
    /// <param name="InitialItemIndex">
    ///     The row the list opens at, at the top of its box — drawn there on the first render, prerendered pages
    ///     included. Applied once, clamped to the rows there are.
    /// </param>
    /// <param name="Anchor">
    ///     The edge the box holds on to as rows come and go: <see cref="VirtualAnchor.End" /> follows the tail while the
    ///     reader is at the bottom, as a log does.
    /// </param>
    /// <param name="Scroller">
    ///     Scrolls the list to a row from code: <c>await _scroller.ScrollTo(index)</c>.
    /// </param>
    [UnconditionalSuppressMessage("Trimming", "IL2091",
        Justification = "T flows through here only via closures over user-supplied delegates. " +
                        "No reflection, no DynamicInvoke; the typed → erased projections are static casts.")]
    public static VirtualizeModel Items<T>(
        Func<VirtualizationContext<T>, Component> Render,
        IEnumerable<T>? Items = null,
        Func<ItemsProviderRequest, ValueTask<ItemsProviderResult<T>>>? ItemsProvider = null,
        int ItemSize = 32,
        int OverscanCount = 10,
        int InitialClientHeight = 400,
        int InitialTotalCount = 0,
        int InitialItemIndex = 0,
        VirtualAnchor Anchor = VirtualAnchor.Start,
        VirtualScroller? Scroller = null)
    {
        ArgumentNullException.ThrowIfNull(Render);

        // Wrap the typed render fragment into a closure over a VirtualizationState. Body
        // changes per render are fine — VirtualizeModel.Updated doesn't reset state on
        // Body swaps, only on Items/ItemsProvider swaps.
        Func<VirtualizationState, Component> body =
            state => Render(new VirtualizationContext<T>(state));

        Delegate? erasedProvider = null;
        if (ItemsProvider is not null)
        {
            erasedProvider = _erasedProviderCache.GetValue(
                ItemsProvider,
                static typed => WrapTypedProvider<T>(
                    (Func<ItemsProviderRequest, ValueTask<ItemsProviderResult<T>>>)typed));
        }

        // Built through the CHAIN, reached by naming the assembly's entry class outright: this class is
        // not a markup host, so the entry is not in scope by simple name here. Qualifying is the same
        // escape the Bs controls use for the `<label>` entry their own `Label` property hides.
        // ItemSize opens it: non-nullable with no initializer, so it is a REQUIRED step (RASK001) and
        // the component does not exist until it has been supplied. Everything else is a setter.
        return global::RaskEntriesRask_Core.VirtualizeModel
            .ItemSize(ItemSize)
            .Body(body)
            .Items(Items)
            .ItemsProvider(erasedProvider)
            .OverscanCount(OverscanCount)
            .InitialClientHeight(InitialClientHeight)
            .InitialTotalCount(InitialTotalCount)
            .InitialItemIndex(InitialItemIndex)
            .Anchor(Anchor)
            .Scroller(Scroller);
    }

    private static Func<ItemsProviderRequest, ValueTask<ItemsProviderResultErased>> WrapTypedProvider<T>(
        Func<ItemsProviderRequest, ValueTask<ItemsProviderResult<T>>> typed) =>
        async req =>
        {
            var result = await typed(req).ConfigureAwait(false);
            var boxed = new object?[result.Items.Count];
            for (var i = 0; i < boxed.Length; i++)
            {
                boxed[i] = result.Items[i];
            }

            return new ItemsProviderResultErased(boxed, result.TotalItemCount);
        };
}
