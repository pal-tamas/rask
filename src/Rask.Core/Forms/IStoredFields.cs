using System.ComponentModel;
using Rask.Values;

namespace Rask.Core.Forms;

/// <summary>
///     The model of a form over an operation, as its generated class tells it to <see cref="OperationForm{TInput}" />, and an
///     entry's request, as it tells it to the entry: the version its save compares, and what it holds, so a save refused as
///     stale can tell whether anything it showed changed. Written by generated code only, not an API to write against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStoredFields
{
    /// <summary>The version of the aggregate the form is saved at.</summary>
    RowVersion Version { get; set; }

    /// <summary>Tells every value the model holds, in an order two models of the type share.</summary>
    /// <param name="shown">Takes the values that are read from the stored aggregate.</param>
    /// <param name="unread">
    ///     Takes the values the form starts without reading them — a secret, a file, a parameter the aggregate holds nothing
    ///     alike for — so a change of what is stored behind one is never seen.
    /// </param>
    void Tell(ICollection<object?> shown, ICollection<object?> unread);
}
