using System.ComponentModel;

namespace Rask.Core.Forms;

/// <summary>
///     What holds an operation's form — an aggregate's editor, <c>Driver.Editor(…)</c> — told by the form, which finds it
///     in its context: what to draw for a record gone since the form was opened, and what was saved. Not an API to write
///     against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IOperationFormHost
{
    /// <summary>What a form inside draws for a record gone since it was opened, when it was given no <c>Missing</c> of its own.</summary>
    Component? Missing { get; }

    /// <summary>Told once a form inside has saved: the editor runs its <c>saved:</c> and closes.</summary>
    /// <param name="saved">
    ///     What the generated form saved: the aggregate its entry handed back, else the id of the one it changed; null from a
    ///     form written by hand.
    /// </param>
    /// <returns>A task that completes once the host has done so.</returns>
    Task Saved(object? saved);
}
