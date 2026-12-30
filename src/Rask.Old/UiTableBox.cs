namespace Rask.Old;

/// <summary>
///     What a heading cell and a data cell of a <see cref="UiTable" /> share: their sticky edge and their class join. Their
///     common look is not here: it is the kit sheet's, written once on their markers (<c>ui.css</c>).
/// </summary>
internal static class UiTableBox
{
    /// <summary>
    ///     Flux's sticky cell: held at the scroll area's left edge in the first column, its right edge in the last. The
    ///     <c>::after</c> hangs off the inner side and carries the shadow once columns have scrolled under it: Flux's
    ///     <c>in-data-scrolled-*</c>, on the marks the runtime writes on the scroll area of a table with a sticky heading
    ///     (<c>data-rask-scroll-edges</c>, rask-hooks/scroll-edges.ts).
    /// </summary>
    internal const string Stuck =
        "z-10 first:sticky first:left-0 last:sticky last:right-0 "
        + "first:after:w-8 first:after:absolute first:after:inset-y-0 first:after:right-0 first:after:translate-x-full first:after:pointer-events-none "
        + "last:after:w-8 last:after:absolute last:after:inset-y-0 last:after:left-0 last:after:-translate-x-full last:after:pointer-events-none "
        + "in-data-scrolled-right:first:after:inset-shadow-[8px_0px_8px_-8px_rgba(0,0,0,0.05)] "
        + "in-data-scrolled-left:last:after:inset-shadow-[-8px_0px_8px_-8px_rgba(0,0,0,0.05)]";

    /// <summary>
    ///     What a sticky part the KIT makes sticky stands on, so the columns scrolled under it do not show through: the
    ///     surface <see cref="UiMain" /> draws, at no weight, so the page's own background on the cell wins.
    /// </summary>
    internal const string Surface = "[:where(&)]:bg-white dark:[:where(&)]:bg-zinc-800";

    /// <summary>Flux's parts, in Flux's order, joined once: the empty ones left out, and null when every one is.</summary>
    internal static string? Join(params string[] parts) =>
        parts.Any(part => part.Length > 0) ? string.Join(' ', parts.Where(part => part.Length > 0)) : null;

    /// <summary>
    ///     The part's own list with the call site's class after it. A table renders thousands of cells, so either is
    ///     handed back as it is when the other is missing, and the two are joined in one exact-size step when both are
    ///     there. Null when neither is: a plain cell writes no class attribute.
    /// </summary>
    internal static string? WithClass(string? list, string? @class)
    {
        if (string.IsNullOrWhiteSpace(@class))
        {
            return list;
        }

        return list is null ? @class.Trim() : string.Concat(list, " ", @class.Trim());
    }
}
