namespace Rask.Core.Forms;

/// <summary>
///     A form model edited by actions as well as by its bound fields: a request whose rows a page adds, marks removed or
///     brings back (<c>r.Lines.Add</c>, <c>row.Remove()</c>, <c>row.Undo()</c>), which no bound field records.
/// </summary>
/// <remarks>
///     A form over a query keeps its working copy over a re-read while it holds the reader's work: a field they changed,
///     or one of these. The generated request of an aggregate whose rows are written through its verbs implements it.
/// </remarks>
public interface IRowEdits
{
    /// <summary>Whether a row has been added, marked removed or brought back since the model was read.</summary>
    bool HasRowEdits { get; }
}
