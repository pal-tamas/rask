namespace Rask.Core;

/// <summary>
///     A <see cref="IChoiceSource{TKey}.Question" /> that can say what it asks otherwise than another: what the log names
///     when a page asks another question in every render.
/// </summary>
internal interface IComparedQuestion
{
    /// <summary>The part of this question that differs from <paramref name="before" />, as the page wrote it.</summary>
    /// <param name="before">The question asked before this one.</param>
    /// <returns>The part — <c>Clock.Now</c>, a captured variable's name —, or null when nothing differs or it cannot be said.</returns>
    string? DiffersFrom(object? before);
}
