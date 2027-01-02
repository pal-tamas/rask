using System.Runtime.CompilerServices;
using Rask.Core.Live;
using Rask.Values;

namespace Rask.Core.Forms;

// A row taken out of the model takes its fields with it: their rules, their messages, what could not be read in them and
// the checks on their way. Decided by the model, not by what is drawn: a field on a tab, in a collapsed section or past a
// virtual list's window is the model's still, and is asked (EditContext.Said says what it refuses). An object the model
// never reached, a field of the page bound inside the form, is no row of it and stays as well.
//
// The form walks the model as its chain runs and as it is checked. A press inside a component of the form draws that component alone, so a row may come
// and go between two walks: a field is met as its control registers it, and the model is looked through for an object no walk has seen.
public sealed partial class EditContext
{
    // The walk of the model that last reached each object: one an earlier walk reached and the last did not is gone. None is
    // kept for a control bound with no form around it, whose context a render makes.
    private ConditionalWeakTable<object, Reach>? _reached;
    private long _walk;
    private WeakReference<LiveRenderContext>? _lookedIn;

    /// <summary>
    ///     Every object the model reaches now. Once all are read, the fields of those it reached before and no longer does are
    ///     forgotten.
    /// </summary>
    internal IEnumerable<object> Reached()
    {
        var reached = _reached ??= [];
        var walk = ++_walk;
        var count = 0;
        foreach (var node in ModelGraphWalker.Walk(Model))
        {
            count++;
            if (!node.GetType().IsValueType)
            {
                reached.GetValue(node, static _ => new Reach()).In = walk;
            }

            yield return node;
        }

        // A walk that stopped at its limit says nothing of what it did not reach.
        if (count < ModelGraphWalker.MaxNodes)
        {
            ForgetUnreached();
        }
    }

    /// <summary>A control of <paramref name="field" /> is drawn: notes whether its object is the model's, if no walk has said so yet.</summary>
    private void Meet(FieldIdentifier field)
    {
        if (_reached is not { } reached)
        {
            return;
        }

        var owner = field.Model;
        while (owner is ValueDraft { Binding: { } binding })
        {
            owner = binding.Whole.Model;
        }

        // What a page or a part holds itself is never a row. One the model didn't hold may have joined it since: asked again, once a drawing.
        if (owner is Component || owner.GetType().IsValueType || (reached.TryGetValue(owner, out var met) && (met.In > 0 || LookedInThisDrawing())))
        {
            return;
        }

        foreach (var node in ModelGraphWalker.Walk(Model).Where(static node => !node.GetType().IsValueType))
        {
            reached.GetValue(node, static _ => new Reach()).In = _walk;
        }

        reached.GetValue(owner, static _ => new Reach());
    }

    private bool LookedInThisDrawing()
    {
        if (LiveRenderContext.CurrentSync is not { } drawing || (_lookedIn?.TryGetTarget(out var last) == true && ReferenceEquals(last, drawing)))
        {
            return true;
        }

        _lookedIn = new WeakReference<LiveRenderContext>(drawing);
        return false;
    }

    /// <summary>Forgets the fields of the objects the model reached before and no longer does.</summary>
    internal void ForgetRemoved()
    {
        foreach (var _ in Reached())
        {
            // Read to its end, where they are forgotten.
        }
    }

    private void ForgetUnreached()
    {
        using var turn = Writing();
        List<FieldIdentifier>? removed = null;
        Collect(_states.Keys, ref removed);
        Collect(_fieldDelegates.Keys, ref removed);
        Collect(_bindingOwners.Keys, ref removed);
        if (_unread is { Count: > 0 } unread)
        {
            Collect(unread.Keys, ref removed);
        }

        foreach (var field in removed ?? [])
        {
            Forget(field);
        }
    }

    // Asked on every render of a form, so nothing is allocated while no row was removed.
    private void Collect<TValue>(Dictionary<FieldIdentifier, TValue>.KeyCollection fields, ref List<FieldIdentifier>? removed)
    {
#pragma warning disable S3267 // hot path: no enumerator/closure allocation
        foreach (var field in fields)
#pragma warning restore S3267
        {
            if (IsRemoved(field.Model))
            {
                (removed ??= []).Add(field);
            }
        }
    }

    // A member of a value object is bound on its draft, which goes with the object that holds the value.
    private bool IsRemoved(object owner) =>
        owner is ValueDraft { Binding: { } binding }
            ? IsRemoved(binding.Whole.Model)
            : _reached is { } reached && reached.TryGetValue(owner, out var reach) && reach.In > 0 && reach.In != _walk;

    private void Forget(FieldIdentifier field)
    {
        _fieldDelegates.Remove(field);
        _bindingOwners.Remove(field);
        _readIn?.Remove(field);
        ForgetUnread(field);

        // What a save was refused for over this row and others is no more so without it.
        ClearFailuresNaming(field);
        if (!_states.Remove(field, out var state))
        {
            return;
        }

        // The run it belongs to disposes the token as it ends.
        state.Cts?.Cancel();
        state.Cts = null;
        state.StickyTimer?.Dispose();
        state.StickyTimer = null;
        if (state.Messages.Length > 0)
        {
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class Reach
    {
        // The walk that last reached it; 0 for an object that was never the model's.
        public long In { get; set; }
    }
}
