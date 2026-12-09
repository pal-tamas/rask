using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     The rows of <typeparamref name="TReferencing" /> that still point at a row whose delete the database refused —
///     what <c>WhenReferenced&lt;TReferencing&gt;(refs =&gt; …)</c> words its sentence from.
/// </summary>
/// <typeparam name="TReferencing">The entity whose rows point at the deleted one: <c>Fueling</c>.</typeparam>
/// <remarks>
///     <code>
/// b.WhenReferenced&lt;Fueling&gt;(refs =&gt; $"{refs.Count} fuelings point at it (e.g. {refs.First.Number}).");
///     </code>
///     <para>
///         <c>First</c> is the first of them on <typeparamref name="TReferencing" />'s read face (<c>FuelingRead</c>), in
///         the order of its key; the read face generates it beside <c>Fueling.Where(…)</c>. Both are read through the
///         tenant in flight: a row of another tenant is neither counted nor named, and when no row is left to name the
///         sentence is the neutral one.
///     </para>
/// </remarks>
#pragma warning disable S2326 // TReferencing is what the read face's generated First extends: ReferencingRows<Fueling>.First is a FuelingRead.
internal sealed class ReferencingRows<TReferencing>
#pragma warning restore S2326
    where TReferencing : class
{
    internal ReferencingRows(int count, object first)
    {
        Count = count;
        FirstRow = first;
    }

    /// <summary>How many rows point at the deleted one — at least one.</summary>
    public int Count { get; }

    /// <summary>The first of them, as its read face. Read through the generated <c>First</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object FirstRow { get; }
}
