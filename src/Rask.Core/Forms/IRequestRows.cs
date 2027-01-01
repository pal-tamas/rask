namespace Rask.Core.Forms;

/// <summary>
///     The rows of a request, in a form that create and update share: <c>r.Lines[i].Name</c>, <c>r.Lines.Add()</c>, <c>r.Lines.Remove(row)</c>. Generated code
///     hands it out, over the list of whichever request the form is for.
/// </summary>
/// <typeparam name="TRow">What a row of either request has: <c>Order.IRequest.ILinesRow</c>.</typeparam>
public interface IRequestRows<TRow> : IReadOnlyList<TRow>
{
    /// <summary>Adds an empty row at the end: <c>r.Chips.Add().From = Today()</c>.</summary>
    /// <returns>The row.</returns>
    TRow Add();

    /// <summary>Takes <paramref name="row" /> away.</summary>
    /// <param name="row">One of the rows.</param>
    /// <returns>Whether it was one of them.</returns>
    bool Remove(TRow row);
}
