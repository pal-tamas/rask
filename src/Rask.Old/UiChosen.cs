using Rask.Core.Live;

namespace Rask.Old;

/// <summary>
///     What a <c>.Choices(…)</c> made: what it was handed, the options drawn now, the search that answers with rows,
///     and whether choosing nothing is an answer — and, for a search that pages, the page after the rows found so far.
/// </summary>
/// <param name="Said">What <c>.Choices(…)</c> was handed, for the next render to compare with.</param>
/// <param name="Draw">Makes the options drawn before the first answer (<see cref="Rows" />).</param>
/// <param name="Find">The search; for one that pages, its first page.</param>
/// <param name="MayBeEmpty">Whether choosing nothing is an answer.</param>
/// <param name="Next">For a search that pages: so many rows (the third) after the first so many (the second), for what was typed.</param>
internal sealed record UiChosen(
    object Said,
    Func<Component?[]> Draw,
    Fn<string, Task<IEnumerable<Component?>>>? Find,
    bool MayBeEmpty,
    Func<string, int, int, Task<IEnumerable<Component?>>>? Next = null)
{
    private Component?[]? _rows;

    /// <summary>What the search asks otherwise than the one before it; null for the first, and where it cannot be said.</summary>
    internal string? Differs { get; init; }

    /// <summary>The options drawn before the first answer: made once, by the first that draws them.</summary>
    /// <remarks>
    ///     Outside the walk, so they are this control's alone. Filed under the page by position, they were the instances
    ///     its next render handed to whichever picker's rows it wrote at that place, while a pillbox nothing had changed
    ///     went on showing them: the wrong list, or — with ids of another type — a form that threw.
    /// </remarks>
    internal Component?[] Rows => _rows ??= LiveRenderContext.OutsideTheWalk(Draw);
}
