using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask;

/// <summary>
///     A form over what a query reads — <c>Ui.Form.Of(Company_).OnSubmit(r =&gt; Company.Update(Id, r))[r =&gt; […]]</c> —
///     editing a working copy of it: skeleton rows while the query loads, its first answer the copy, a re-read taken in
///     silently while the reader has changed nothing, and a "someone changed this meanwhile" with a reload once they have.
/// </summary>
/// <remarks>
///     Not Flux's, which leaves forms to the page: the owner's (2026-12-07). The submit is handed the copy; a save made
///     since it was read is still refused as stale at the form's top when it is submitted anyway. Its rules are the model's
///     as <c>Form.Model(m)</c>'s are — for an entry's request (<c>Company.UpdateRequest.Of(id)</c>) the entry's own.
/// </remarks>
/// <typeparam name="T">What the query reads: the form's model.</typeparam>
public sealed class UiQueryForm<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : Component
    where T : class
{
    private Query<T> _query = null!;
    private Component? _holder;
    private Func<T, Task>? _submit;
    private Func<T, Component?>? _body;

    // The copy the form edits, and the answer of the query it was taken from.
    private T? _copy;
    private T? _from;

    internal UiQueryForm()
    {
    }

    /// <summary>The form's content over the working copy: <c>[r =&gt; [Ui.Field.Bind(() =&gt; r.Name), Ui.Button.Submit["Save"]]]</c>.</summary>
    /// <param name="body">The content, given the copy.</param>
    public UiQueryForm<T> this[Func<T, Component?> body]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(body);
            _body = body;
            return this;
        }
    }

    /// <summary>What a submit does with the working copy: <c>.OnSubmit(r =&gt; Company.Update(Id, r))</c>.</summary>
    /// <param name="submit">The submit, handed the copy.</param>
    /// <returns>The same form.</returns>
    public UiQueryForm<T> OnSubmit(Func<T, Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        _submit = submit;
        return this;
    }

    internal void Wire(Query<T> query, Component? holder) => (_query, _holder) = (query, holder);

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (_query.Data is not { } read)
        {
            return _query.IsError ? Ui.Callout.Danger.Heading(_query.Error?.Message) : Loading();
        }

        var changed = false;
        if (_copy is null || (!ReferenceEquals(read, _from) && !Edited(_copy)))
        {
            (_copy, _from) = (read, read);
        }
        else if (!ReferenceEquals(read, _from))
        {
            changed = true;
        }

        if (_holder is not null)
        {
            PlainForm.Hold(_copy, _holder);
        }

        var copy = _copy;
        var form = Form.Model(copy);
        if (_submit is { } submit)
        {
            form = form.OnSubmit(submit);
        }

        return form[
            changed ? Meanwhile() : null,
            _body?.Invoke(copy)
        ];
    }

    // Whether the reader has changed a field of the copy: then a re-read does not write over what they typed.
    private static bool Edited(T copy) =>
        LiveRenderContext.CurrentSync?.GetOrCreateEditContext(copy) is { AnyModified: true };

    private Component Meanwhile() =>
        Ui.Callout.Warning.Heading(RaskStrings.Get(RaskString.FormChangedMeanwhile, "Someone changed this meanwhile."))
            .Actions(Ui.Button.Sm.OnClick(Reload)[RaskStrings.Get(RaskString.FormReload, "Reload")]);

    private void Reload()
    {
        if (_query.Data is { } read)
        {
            (_copy, _from) = (read, read);
        }
    }

    // Rows of skeleton where the fields will stand, while the query reads.
    private static Component Loading() =>
        Ui.SkeletonGroup[
            Ui.SkeletonLine,
            Ui.SkeletonLine,
            Ui.SkeletonLine
        ];
}
