using Rask.Core.Live;

namespace Rask.Core.Forms;

// What a submit handler's field failures leave on the form (FieldFailurePlacement puts them here). A
// failure is held as ONE thing over every field it names, which is what lets a correction to any of them
// take it off all of them: a taken (year, number) pair stops being taken the moment either changes.
public sealed partial class EditContext
{
    private List<PlacedFailure>? _failures;

    // The live field whose keystroke is being handled, from the write to the end of its validation.
    private FieldIdentifier? _typedInto;

    // Latched by the first render that asks for the form's own messages: a summary, or an error for the
    // model itself. Never reset: a summary inside a cached component is not asked again on a later render.
    private bool _showsFormMessages;

    /// <summary>Whether a render has drawn the messages that belong to the form and to no field.</summary>
    internal bool ShowsFormMessages => _showsFormMessages;

    /// <summary>Whether a rule of <paramref name="field" />'s own says what is wrong with it, whatever a check of the whole says too.</summary>
    internal bool IsRefusedByItsOwnRule(FieldIdentifier field) =>
        _states.TryGetValue(field, out var state) && state.ByRules.Length > 0;

    /// <summary>Whether a control on the form is bound to <paramref name="field" />.</summary>
    internal bool IsBound(FieldIdentifier field) =>
        _bindingOwners.ContainsKey(field) || _fieldDelegates.ContainsKey(field);

    /// <summary>
    ///     Whether <paramref name="field" /> holds a message, or is marked by a failure whose message is
    ///     under another field.
    /// </summary>
    internal bool IsInvalid(FieldIdentifier field)
    {
        MarkReader();
        if (_states.TryGetValue(field, out var state) && state.Messages.Length > 0)
        {
            return true;
        }

        // A loop, not a lambda: this is asked by every bound control on every render.
        if (_failures is { Count: > 0 } failures)
        {
#pragma warning disable S3267 // hot path: no enumerator/closure allocation
            foreach (var failure in failures)
#pragma warning restore S3267
            {
                if (Array.IndexOf(failure.Marked, field) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     Records one failure: its message under each of <paramref name="under" />, and
    ///     <paramref name="marked" /> invalid without one. Every field is touched, so the next keystroke
    ///     in one validates it again. <paramref name="checkedFor" /> is the field whose commit found it,
    ///     for a failure found before the save: the next check of that field replaces it. <paramref name="waiting" /> are
    ///     the fields such a failure names, those it does not show yet among them: a change to any of them takes it off.
    /// </summary>
    internal void AddFailure(
        string message, FieldIdentifier[] under, FieldIdentifier[] marked, FieldIdentifier? checkedFor = null,
        FieldIdentifier[]? waiting = null)
    {
        using var turn = Writing();
        (_failures ??= []).Add(new PlacedFailure(message, under, marked, waiting ?? [], checkedFor));
        foreach (var field in under)
        {
            Say(GetOrCreate(field), message);
            NotifyFieldTouched(field);
        }

        foreach (var field in marked)
        {
            NotifyFieldTouched(field);
        }

        ValidationStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Whether the reader has been to a part of the member at <paramref name="path" /> — a field of a row of
    ///     <c>Lines</c>, <c>Price.Amount</c> of <c>Price</c> — or has submitted the form, which asks about every one.
    /// </summary>
    internal bool IsTouchedWithin(string path) =>
        _refusals > 0
        || _states.Any(state => state.Value.Touched && FieldPath.Of(Model, state.Key) is { } at && at.Length > path.Length
                                && at[path.Length] is '.' or '[' && at.StartsWith(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Takes off what the last check of <paramref name="field" /> found, and leaves what a save was refused for.</summary>
    internal void ClearChecked(FieldIdentifier field) => RemoveFailures(field, checkedOnly: true);

    /// <summary>
    ///     Says a keystroke of a live field is being handled, until <see cref="TypingDone" />: whatever
    ///     validates <paramref name="field" /> meanwhile — the bind itself, an <c>AfterBind</c> that rewrites
    ///     the value — is validating a value still being typed.
    /// </summary>
    internal void TypingInto(FieldIdentifier field) => _typedInto = field;

    /// <inheritdoc cref="TypingInto" />
    internal void TypingDone() => _typedInto = null;

    private bool IsTypedInto(FieldIdentifier field) => _typedInto is { } typed && typed.Equals(field);

    /// <summary>The model itself, with no field name: where a message about the whole form is kept.</summary>
    internal FieldIdentifier FormSlot => FormField;

    private void NoteFormMessagesRead()
    {
        NoteAllReadIn();
        if (!_showsFormMessages && LiveRenderContext.CurrentSync is not null)
        {
            _showsFormMessages = true;
        }
    }

    private void NoteMessagesRead(FieldIdentifier field)
    {
        NoteReadIn(field);
        if (!_showsFormMessages && field.FieldName.Length == 0 && ReferenceEquals(field.Model, Model)
            && LiveRenderContext.CurrentSync is not null)
        {
            _showsFormMessages = true;
        }
    }

    // What validating one field starts with. Its rules are about to run again, and a failure a submit
    // handler threw is not one of them: that stays until the value changes or the form is submitted.
    private void ClearRuleMessages(FieldIdentifier field)
    {
        using var turn = Writing();
        if (!_states.TryGetValue(field, out var state) || state.Messages.Length == 0)
        {
            return;
        }

        state.ByRules = [];
        state.Messages = _failures is { Count: > 0 } failures
            ? [.. failures.Where(failure => Array.IndexOf(failure.Under, field) >= 0).Select(static failure => failure.Message)]
            : [];

        ValidationStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // Takes every failure that names `field`, or that its commit found, off ALL the fields it names.
    private void ClearFailuresNaming(FieldIdentifier field) => RemoveFailures(field, checkedOnly: false);

    private void RemoveFailures(FieldIdentifier field, bool checkedOnly)
    {
        using var turn = Writing();
        if (_failures is not { Count: > 0 } failures)
        {
            return;
        }

        var cleared = false;
        for (var i = failures.Count - 1; i >= 0; i--)
        {
            var failure = failures[i];
            var found = failure.CheckedFor is { } origin && origin.Equals(field);
            var names = !checkedOnly && failure.Names(field);
            if (!found && !names)
            {
                continue;
            }

            failures.RemoveAt(i);
            foreach (var under in failure.Under)
            {
                TakeOff(under, failure.Message);
            }

            cleared = true;
        }

        if (cleared)
        {
            ValidationStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The first message of those words, as a list's Remove takes it — unless the field's own rule or another failure says
    // the same: one dry run is told again as each field is left, and what the last of them said is not the only one's.
    private void TakeOff(FieldIdentifier field, string message)
    {
        if (_failures?.Exists(failure => string.Equals(failure.Message, message, StringComparison.Ordinal)
                                         && Array.IndexOf(failure.Under, field) >= 0) == true)
        {
            return;
        }

        if (_states.GetValueOrDefault(field) is { } state && Array.IndexOf(state.ByRules, message) < 0
            && Array.IndexOf(state.Messages, message) is >= 0 and var at)
        {
            state.Messages = [.. state.Messages[..at], .. state.Messages[(at + 1)..]];
        }
    }

    private bool ClearFailures()
    {
        if (_failures is not { Count: > 0 } failures)
        {
            return false;
        }

        failures.Clear();
        return true;
    }

    private sealed record PlacedFailure(
        string Message, FieldIdentifier[] Under, FieldIdentifier[] Marked, FieldIdentifier[] Waiting, FieldIdentifier? CheckedFor)
    {
        internal bool Names(FieldIdentifier field) =>
            Array.IndexOf(Under, field) >= 0 || Array.IndexOf(Marked, field) >= 0 || Array.IndexOf(Waiting, field) >= 0;
    }
}
