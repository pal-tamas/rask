using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Core.Live;

namespace Rask.Core.Forms;

// Which messages the walk in progress has drawn: read by a message part of a field, or by one that reads them all. A
// component that reads them is never served from the render cache, so one that is on the page has read them in this walk.
public sealed partial class EditContext
{
    private Dictionary<FieldIdentifier, long>? _readIn;
    private long _allReadIn;

    /// <summary>
    ///     What the form refuses and the walk so far has drawn nowhere, for the reader: the field's name and its message, a
    ///     message about the whole form as it is.
    /// </summary>
    internal List<string> Unsaid()
    {
        MarkReader();
        var unsaid = new List<string>();
        LiveRenderContext.RenderOwner(out var walk);
        if (walk == 0 || _allReadIn == walk)
        {
            return unsaid;
        }

        foreach (var (field, state) in _states)
        {
            if (state.Messages.Length > 0 && _readIn?.GetValueOrDefault(field) != walk)
            {
                unsaid.AddRange(state.Messages.Select(message => field.FieldName.Length == 0 ? message : $"{NameOf(field)}: {message}"));
            }
        }

        return unsaid;
    }

    private void NoteReadIn(FieldIdentifier field)
    {
        LiveRenderContext.RenderOwner(out var walk);
        if (walk != 0)
        {
            (_readIn ??= [])[field] = walk;
        }
    }

    private void NoteAllReadIn()
    {
        LiveRenderContext.RenderOwner(out var walk);
        if (walk != 0)
        {
            _allReadIn = walk;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A bound member of the form's model, whose public properties its binding preserves.")]
    private static string NameOf(FieldIdentifier field) =>
        field.Model.GetType().GetProperty(field.FieldName, BindingFlags.Public | BindingFlags.Instance) is { } member
        && DisplayNames.Of(member) is { } displayed
            ? displayed
            : DisplayNames.Words(field.FieldName);
}
