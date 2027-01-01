using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Messaging;
using Rask.Wire;

namespace Rask.Old;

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
    private string? _question;
    private Func<T, Task>? _invalid;
    private FormLook _look = new();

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
        (_asksBeforeLeaving, _question) = (asks, null);
        return this;
    }

    /// <summary>The question the form asks before it is left, in the page's own words: <c>.ConfirmLeave("Leave without saving the order?")</c>.</summary>
    /// <param name="message">The question; null asks the framework's own.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> ConfirmLeave(string? message)
    {
        (_asksBeforeLeaving, _question) = (true, message);
        return this;
    }

    /// <summary>What a toast says once a save went through: never for one that was refused, that met a colleague's change or that failed.</summary>
    /// <param name="words">What it says; null says nothing.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Saved(string? words)
    {
        _look.Saved = words;
        return this;
    }

    /// <summary>The <c>&lt;form&gt;</c>'s <c>id</c>.</summary>
    /// <param name="id">The id; null for none.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Id(string? id)
    {
        _look.Id = id;
        return this;
    }

    /// <summary>The <c>&lt;form&gt;</c>'s own classes: <c>.Class("grid gap-4", wide ? "w-full" : null)</c>, null and blank parts left out.</summary>
    /// <param name="parts">The class names, in order.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Class(params ReadOnlySpan<string?> parts)
    {
        _look.Class = BuilderRuntime.JoinClasses(parts);
        return this;
    }

    /// <summary>The <c>&lt;form&gt;</c>'s inline <c>style</c>.</summary>
    /// <param name="style">The declarations; null for none.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Style(string? style)
    {
        _look.Style = style;
        return this;
    }

    /// <summary>Sets one <c>data-{name}</c> attribute on the <c>&lt;form&gt;</c>; a null value renders it bare.</summary>
    /// <param name="name">The part after <c>data-</c>.</param>
    /// <param name="value">The value, or null for a bare attribute.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Data(string name, string? value)
    {
        _look.SetData(name, value);
        return this;
    }

    /// <summary>Sets several <c>data-*</c> attributes on the <c>&lt;form&gt;</c> at once; an empty list sets none.</summary>
    /// <param name="pairs">Name/value pairs, each name the part after <c>data-</c>.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Data(params ReadOnlySpan<(string Name, string? Value)> pairs)
    {
        _look.SetData(pairs);
        return this;
    }

    /// <summary>Sets one attribute on the <c>&lt;form&gt;</c> verbatim — the escape hatch; a null value renders it bare.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value, or null for a bare attribute.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Attributes(string name, string? value)
    {
        _look.SetAttributes(name, value);
        return this;
    }

    /// <summary>Sets several attributes on the <c>&lt;form&gt;</c> verbatim at once; an empty list sets none.</summary>
    /// <param name="pairs">Name/value pairs.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> Attributes(params ReadOnlySpan<(string Name, string? Value)> pairs)
    {
        _look.SetAttributes(pairs);
        return this;
    }

    /// <summary>
    ///     Runs on a submit the form's own validation refuses, before <see cref="OnSubmit(Func{T, Task})" /> is tried:
    ///     <c>.OnInvalidSubmit(r =&gt; …)</c>.
    /// </summary>
    /// <param name="invalid">What follows a refused submit, handed the model as it was submitted.</param>
    /// <returns>The same form.</returns>
    public UiForm<T> OnInvalidSubmit(Func<T, Task> invalid)
    {
        ArgumentNullException.ThrowIfNull(invalid);
        _invalid = invalid;
        return this;
    }

    internal UiForm<T> Over(T? model, Query<T>? query)
    {
        (_model, _query, _asksBeforeLeaving, _question, _invalid, _look) = (model, query, true, null, null, new FormLook());
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        _look.ConfirmLeave = _asksBeforeLeaving
            ? _question ?? RaskStrings.Get(RaskString.ConfirmLeaveQuestion, "Leave without saving?")
            : string.Empty;
        if (_query is { } query)
        {
            var over = Form.Model(query)
                .Looking(_look)
                .Loading(Skeleton())
                .Failed(static e => Failed(e))
                .ChangedMeanwhile(static reload => Meanwhile(reload));
            over = _submit is { } submit ? over.OnSubmit(submit) : over;
            return (_invalid is { } refused ? over.OnInvalidSubmit(refused) : over)[r => [_body?.Invoke(r)]];
        }

        if (_model is not { } model)
        {
            return null;
        }

        var form = _look.Applied(Form.Model(model));
        form = _submit is { } held ? form.OnSubmit(held) : form;
        form = _invalid is { } invalid ? form.OnInvalidSubmit(invalid) : form;
        return form[_ => [_body?.Invoke(model)]];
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
