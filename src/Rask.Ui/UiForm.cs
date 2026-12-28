using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;
using Rask.Core.Messaging;
using Rask.Wire;

namespace Rask;

/// <summary>
///     The kit's form over a model — <c>Ui.Form.Model(Model).OnSubmit(r =&gt; Company.Create(r))[r =&gt; […]]</c> — a
///     request the page holds, or a working copy of what a query reads.
/// </summary>
/// <remarks>
///     Not Flux's, which leaves forms to the page: the owner's (2026-12-07). What it does is Core's — <c>Form.Model(m)</c>,
///     and over a query <c>Form.Model(query)</c> (<see cref="Rask.Core.Forms.QueryForm{T}" />) with its working copy and
///     its "someone changed this meanwhile" — and this is their look: skeleton rows while the query reads, a callout for
///     a failed read and for the change made meanwhile.
/// </remarks>
/// <typeparam name="T">The form's model.</typeparam>
public sealed partial class UiForm<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : Component
    where T : class
{
    private T? _model;
    private Query<T>? _query;
    private Func<T, Task>? _submit;
    private Func<T, Component?>? _body;
    private bool _asksBeforeLeaving = true;
    private string? _class;

    internal UiForm()
    {
    }

    /// <summary>The form's content over its model: <c>[r =&gt; [Ui.Field.Bind(() =&gt; r.Name), Ui.Button.Submit["Save"]]]</c>.</summary>
    /// <param name="body">The content, given the model — the working copy, over a query.</param>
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

    /// <summary>
    ///     Whether the form asks before the reader loses what they changed in it — by a link, a reload, or closing the
    ///     dialog it stands in. On unless said otherwise: <c>.ConfirmLeave(false)</c> turns it off for this form.
    /// </summary>
    /// <remarks>
    ///     Saving, and the form's own Cancel (<c>Ui.FormButtons</c>), never ask, and neither does a form whose values
    ///     are what it opened with. The question and its answers are the app's <c>RaskStrings</c>
    ///     (<c>ConfirmLeaveQuestion</c>, <c>ConfirmLeaveStay</c>, <c>ConfirmLeaveLeave</c>), asked in <c>Ui.ConfirmLeave</c>.
    /// </remarks>
    /// <param name="asks">False to leave the form unguarded.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> ConfirmLeave(bool asks)
    {
        _asksBeforeLeaving = asks;
        return this;
    }

    /// <summary>Classes for the call site, on the <c>&lt;form&gt;</c>: <c>.Class("grid gap-4 sm:grid-cols-2")</c>.</summary>
    /// <param name="class">The classes; null for none.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Class(string? @class)
    {
        _class = @class;
        return this;
    }

    internal void Over(T? model, Query<T>? query) => (_model, _query, _asksBeforeLeaving, _class) = (model, query, true, null);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var question = _asksBeforeLeaving ? RaskStrings.Get(RaskString.ConfirmLeaveQuestion, "Leave without saving?") : null;
        if (_query is { } query)
        {
            var over = Form.Model(query)
                .ConfirmLeave(question)
                .Loading(Skeleton())
                .Class(_class)
                .Failed(static e => Failed(e))
                .ChangedMeanwhile(static reload => Meanwhile(reload));
            return (_submit is { } submit ? over.OnSubmit(submit) : over)[r => [_body?.Invoke(r)]];
        }

        if (_model is not { } model)
        {
            return null;
        }

        var form = Form.Model(model);
        var submitted = _submit is { } held ? form.OnSubmit(held) : form;
        var guarded = question is not null ? submitted.ConfirmLeave(question) : submitted;
        var classed = _class is { } given ? guarded.Class(given) : guarded;
        return classed[_ => [_body?.Invoke(model)]];
    }

    // A record that is gone is no error: said as an aggregate's editor says it, or in the app's own refusal's words. What
    // went wrong says that it was recorded, never the exception's own text.
    private static UiCallout Failed(Exception thrown)
    {
        if (Refusal.Of<NotFound>(thrown) is { } missing)
        {
            return Ui.Callout.Warning.Role("alert").Heading(
                missing is RowMissing ? RaskStrings.Get(RaskString.EditorNotFound, "It is not there any more.") : missing.Sentence);
        }

        return Ui.Callout.Danger.Role("alert").Heading(Refusal.Told(thrown, "a form's query"));
    }

    // It stands above the page's own fields, at the distance the kit keeps between the parts of a form (space-y-6).
    private static UiCallout Meanwhile(Action reload) =>
        Ui.Callout.Warning.Class("mb-6").Heading(RaskStrings.Get(RaskString.FormChangedMeanwhile, "Someone changed this meanwhile."))
            .Actions(Ui.Button.Sm.OnClick(() => reload())[RaskStrings.Get(RaskString.FormReload, "Reload")]);

    // Rows of skeleton where the fields will stand, while the query reads.
    private static Component Skeleton() =>
        Ui.SkeletonGroup[
            Ui.SkeletonLine,
            Ui.SkeletonLine,
            Ui.SkeletonLine
        ];
}
