using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask;

/// <summary>
///     The kit's form over a model — <c>Ui.Form.Model(Model).OnSubmit(r =&gt; Company.Create(r))[r =&gt; […]]</c> — a
///     request the page holds, or a working copy of what a query reads: skeleton rows while the query loads, its first
///     answer the copy, a re-read taken in silently while the reader has changed nothing, and a "someone changed this
///     meanwhile" with a reload once they have.
/// </summary>
/// <remarks>
///     Not Flux's, which leaves forms to the page: the owner's (2026-12-07). The submit is handed the copy; a save made
///     since it was read is still refused as stale at the form's top when it is submitted anyway. Its rules are the model's
///     as <c>Form.Model(m)</c>'s are — for an entry's request (<c>Company.UpdateRequest.Of(id)</c>) the entry's own.
/// </remarks>
/// <typeparam name="T">What the query reads: the form's model.</typeparam>
public sealed class UiForm<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : Component
    where T : class
{
    private T? _model;
    private Query<T>? _query;
    private Component? _holder;
    private Func<T, Task>? _submit;
    private Func<T, Component?>? _body;

    // The copy the form edits, and the answer of the query it was taken from.
    private T? _copy;
    private T? _from;

    internal UiForm()
    {
    }

    /// <summary>The form's content over the working copy: <c>[r =&gt; [Ui.Field.Bind(() =&gt; r.Name), Ui.Button.Submit["Save"]]]</c>.</summary>
    /// <param name="body">The content, given the copy.</param>
    public UiForm<T> this[Func<T, Component?> body]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(body);
            _body = body;
            return this;
        }
    }

    /// <summary>What a submit does with the model: <c>.OnSubmit(r =&gt; Company.Update(Id, r))</c>.</summary>
    /// <param name="submit">The submit, handed the model — the working copy, over a query.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> OnSubmit(Func<T, Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        _submit = submit;
        return this;
    }

    /// <summary>A submit that reads the model itself — a command of the page: <c>.OnSubmit(Save)</c>.</summary>
    /// <param name="submit">The submit.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> OnSubmit(Func<Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        _submit = _ => submit();
        return this;
    }

    internal void HeldBy(Component? holder) => _holder = holder;

    internal void Over(T? model, Query<T>? query) => (_model, _query) = (model, query);

    /// <inheritdoc />
    protected override Component? Render()
    {
        if ((_model ?? _query?.Data) is not { } read)
        {
            return _query is { IsError: true } failed ? Ui.Callout.Danger.Heading(failed.Error?.Message) : Loading();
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
            FormHolders.Hold(_copy, _holder);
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
        if (_query?.Data is { } read)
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
