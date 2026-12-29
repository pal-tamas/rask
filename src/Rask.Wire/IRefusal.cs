using Rask.Wire;

namespace Rask;

/// <summary>
///     What every refusal is, whichever it is — an <see cref="UnprocessableContent" />, a <see cref="Conflict" />, a
///     <see cref="NotFound" />, a <see cref="Forbidden" />: a sentence for the person who asked, and the fields it is about.
/// </summary>
/// <remarks>For what is told of one row among many (<c>RowsRefused&lt;TRow&gt;</c>), which any of the four may refuse.</remarks>
public interface IRefusal : IFieldFailures
{
    /// <summary>Why it was refused, written for the person who asked.</summary>
    string Sentence { get; }
}
