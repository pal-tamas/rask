using System.Diagnostics.CodeAnalysis;
using Rask.Core.Components;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Values;

namespace Rask.Core.Forms;

/// <summary>
///     A form over what a query reads — <c>Form.Model(Model).OnSubmit(r =&gt; Company.Update(Id, r))[r =&gt; […]]</c> with
///     <c>Query&lt;Company.UpdateRequest&gt; Model =&gt; Query(() =&gt; Company.UpdateRequest.Of(Id))</c> — editing a working
///     copy of it.
/// </summary>
/// <remarks>
///     <para>
///         The query's first answer is the copy, and the reader's until they save it or ask for another: a re-read that
///         holds something else is never written into it, whatever the reader has done, since what they are typing is in the
///         browser alone until they leave the field. <see cref="ChangedMeanwhile" /> is drawn above the fields instead, handed
///         the reload that takes the record as it is stored now. The form's own save is no change made meanwhile: what it
///         stored is taken in as the query reads it. The submit is handed the copy; an entry called with a request
///         (<c>Company.UpdateRequest</c>) compares what the copy was read with to what is stored then.
///     </para>
///     <para>
///         Until the query has answered the form draws <see cref="Loading" />, and a query that failed draws
///         <see cref="Failed" /> — unless given, a line that says the record is not there any more, or that it could not be
///         read; a record that is not there (<c>NotFound</c>) answers the page's first request 404. An app says those three once, for all its forms, with a <see cref="QueryFormLook" />.
///     </para>
/// </remarks>
/// <typeparam name="T">What the query reads: the form's model.</typeparam>
[SkipFactory]
public sealed partial class QueryForm<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : Component, IShownForm
    where T : class
{
    private Query<T>? _query;
    private Func<T, Task>? _submit;
    private Func<T, FormSubmit, IEnumerable<Component?>> _body = static (_, _) => [];
    private Func<T, Task>? _invalid;
    private FormLook _look = new();
    private Component? _loading;
    private Func<Exception, Component?>? _failed;
    private Func<Action, Component?>? _changed;

    // The copy the form edits, the answer of the query looked at last, and the question (whose record) the copy answers.
    private T? _copy;
    private T? _from;
    private object? _question;

    // What the copy held as it was taken, or as it was last saved: what a re-read is compared with.
    private StoredFields? _held;

    // What was sent by a submit that ended well and named no save of the request: the query may read it as saved another way.
    private StoredFields? _sent;

    // The form's own save, until the query has read it again; whether a submit is running; whether a change is drawn.
    private OwnSave? _own;
    private bool _submitting;
    private bool _changedMeanwhile;

    internal QueryForm()
    {
    }

    /// <summary>The form's content over the working copy: <c>[r =&gt; [Input.Bind(() =&gt; r.Name), Button["Save"]]]</c>.</summary>
    /// <param name="body">The content, given the copy.</param>
    public QueryForm<T> this[Func<T, IEnumerable<Component?>> body]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(body);
            _body = (copy, _) => body(copy);
            return this;
        }
    }

    /// <summary>The content over the working copy and how its submit is going: <c>[(r, submit) =&gt; […, Button.Disabled(submit.Submitting)["Save"]]]</c>.</summary>
    /// <param name="body">The content, given the copy and what the submit is doing.</param>
    public QueryForm<T> this[Func<T, FormSubmit, IEnumerable<Component?>> body]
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
    public QueryForm<T> OnSubmit(Func<T, Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        _submit = submit;
        return this;
    }

    /// <summary>A submit that reads the copy itself — a command of the page: <c>.OnSubmit(Save)</c>.</summary>
    /// <param name="submit">The submit.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> OnSubmit(Func<Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        _submit = _ => submit();
        return this;
    }

    /// <summary>What stands where the fields will, while the query reads: <c>.Loading(P["Loading…"])</c>. Nothing by default.</summary>
    /// <param name="loading">The stand-in.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Loading(Component? loading)
    {
        _loading = loading;
        return this;
    }

    /// <summary>
    ///     What stands in for the form when the query failed: <c>.Failed(e =&gt; P[e is NotFound gone ? gone.Sentence : "It could
    ///     not be read."])</c>. Unless given, a record that is not there says so, in its own sentence where the app has one, and
    ///     of anything else the reader is told that it was recorded. An exception's message is written for the log, never for the reader.
    /// </summary>
    /// <param name="failed">The stand-in, given what the query threw.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Failed(Func<Exception, Component?> failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        _failed = failed;
        return this;
    }

    /// <summary>
    ///     What is drawn above the fields once the query read the record afresh with something the copy was not read with:
    ///     <c>.ChangedMeanwhile(reload =&gt; Div[…, Button.OnClick(reload)["Reload"]])</c>. By default a status line saying
    ///     "Someone changed this meanwhile." with a "Reload" button.
    /// </summary>
    /// <param name="changed">What is drawn, given the reload that drops the reader's input for the record as read now.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> ChangedMeanwhile(Func<Action, Component?> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        _changed = changed;
        return this;
    }

    // Filed at its place in the walk as a chain entry is, so its working copy outlives a render; claimed by the key the
    // seed carried, as a generated opening's component is.
    internal static QueryForm<T> Made(Query<T> query, object? key)
    {
        ArgumentNullException.ThrowIfNull(query);
#pragma warning disable RASK014 // filed in the walk as a generated opening files its component
        var form = LiveRenderContext.Walking is { } context
            ? context.GetOrCreateEntry(static _ => new QueryForm<T>(), static (_, _) => { }, 0UL, hasLifecycle: true,
                copy: static (_, _, _) => { })
            : new QueryForm<T>();
#pragma warning restore RASK014
        form = BuilderRuntime.ClaimKey(form, key);
        if (key is not null)
        {
            form.Key = key;
        }

        (form._query, form._invalid, form._look) = (query, null, new FormLook());
        return form;
    }

    /// <summary>Asks before the reader leaves the form changed and not saved, as a hand form's <c>.ConfirmLeave("…")</c> does.</summary>
    /// <param name="message">The question asked; null asks nothing.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> ConfirmLeave(string? message)
    {
        _look.ConfirmLeave = message;
        return this;
    }

    /// <summary>The same in the framework's own words, "Leave without saving?", read from the app's <c>RaskStrings</c>.</summary>
    /// <returns>The same form.</returns>
    public QueryForm<T> ConfirmLeave() => ConfirmLeave(BuilderRuntime.LeaveQuestion);

    /// <summary>Whether it asks before the reader leaves it changed and not saved. With an <c>OnSubmit</c> it does by itself; <c>.ConfirmLeave(false)</c> asks nothing.</summary>
    /// <param name="asks">Whether it asks, in the framework's own words.</param>
    /// <returns>This form.</returns>
    public QueryForm<T> ConfirmLeave(bool asks) => ConfirmLeave(asks ? BuilderRuntime.LeaveQuestion : string.Empty);

    /// <summary>The <c>&lt;form&gt;</c>'s <c>id</c>.</summary>
    /// <param name="id">The id; null for none.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Id(string? id)
    {
        _look.Id = id;
        return this;
    }

    /// <summary>The <c>&lt;form&gt;</c>'s own classes: <c>.Class("grid gap-4", wide ? "w-full" : null)</c>, null and blank parts left out.</summary>
    /// <param name="parts">The class names, in order.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Class(params ReadOnlySpan<string?> parts)
    {
        _look.Class = BuilderRuntime.JoinClasses(parts);
        return this;
    }

    /// <summary>The <c>&lt;form&gt;</c>'s inline <c>style</c>.</summary>
    /// <param name="style">The declarations; null for none.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Style(string? style)
    {
        _look.Style = style;
        return this;
    }

    /// <summary>Sets one <c>data-{name}</c> attribute on the <c>&lt;form&gt;</c>; a null value renders it bare.</summary>
    /// <param name="name">The part after <c>data-</c>.</param>
    /// <param name="value">The value, or null for a bare attribute.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Data(string name, string? value)
    {
        _look.SetData(name, value);
        return this;
    }

    /// <summary>Sets several <c>data-*</c> attributes on the <c>&lt;form&gt;</c> at once; an empty list sets none.</summary>
    /// <param name="pairs">Name/value pairs, each name the part after <c>data-</c>.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Data(params ReadOnlySpan<(string Name, string? Value)> pairs)
    {
        _look.SetData(pairs);
        return this;
    }

    /// <summary>Sets one attribute on the <c>&lt;form&gt;</c> verbatim — the escape hatch; a null value renders it bare.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value, or null for a bare attribute.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Attributes(string name, string? value)
    {
        _look.SetAttributes(name, value);
        return this;
    }

    /// <summary>Sets several attributes on the <c>&lt;form&gt;</c> verbatim at once; an empty list sets none.</summary>
    /// <param name="pairs">Name/value pairs.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Attributes(params ReadOnlySpan<(string Name, string? Value)> pairs)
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
    public QueryForm<T> OnInvalidSubmit(Func<T, Task> invalid)
    {
        ArgumentNullException.ThrowIfNull(invalid);
        _invalid = invalid;
        return this;
    }

    // The kit's form hands its own steps on as they are.
    internal QueryForm<T> Looking(FormLook look)
    {
        _look = look;
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var app = Context.Get<QueryFormLook>();
        if (_query is not { Data: { } read } query)
        {
            _copy = null;
            if (_query is not { Error: { } error })
            {
                return Waiting();
            }

            // The address of a record that is not there: the page stays, says so, and the first response answers 404.
            if (Refusal.Of<NotFound>(error) is not null
                && LiveRenderContext.CurrentSync?.Services?.GetService(typeof(RouteState)) is RouteState route)
            {
                route.MarkSaidMissing();
            }

            return (_failed ?? app?.Failed ?? DefaultFailed)(error);
        }

        var copy = Copied(query, read);
        var changed = _changedMeanwhile;
        var form = Form.Model(copy);
        if (AutoCallback.Wrap(_submit) is { } submit)
        {
            var fields = LiveRenderContext.CurrentSync?.GetOrCreateEditContext(copy);
            form = form.OnSubmit(r => Submitted(submit, r, fields));
        }

        if (_invalid is { } invalid)
        {
            form = form.OnInvalidSubmit(invalid);
        }

        form = _look.Applied(form);

        // Built in the form's own walk, as its children are, so what they hold lives as long as the form does.
        return form[(r, submit) => changed ? [(_changed ?? app?.ChangedMeanwhile ?? DefaultChanged)(Reload), .. _body(r, submit)] : _body(r, submit)];

        Component? Waiting() => _loading ?? app?.Loading?.Invoke();
    }

    // The copy the form edits: the reader's own until their save has been read again, the query asks for another record, or
    // they reload it.
    private T Copied(Query<T> query, T read)
    {
        if (_copy is not { } copy)
        {
            return Take(query, read);
        }

        // The record before stays while another one is read.
        if (ReferenceEquals(read, _from) || _submitting || query.IsPlaceholder)
        {
            return copy;
        }

        if (!ReferenceEquals(query.Question, _question))
        {
            return Take(query, read);
        }

        if (_own is { } own)
        {
            if (own.IsAfter(read))
            {
                _from = read;
                return copy;
            }

            _own = null;
            if (own.IsIn(read) && own.Replaces(copy, read, _held!))
            {
                return Take(query, read);
            }
        }

        _from = read;
        var now = StoredFields.OfAny(read);
        _changedMeanwhile = !now.ShowsAs(_held!) && !(_sent is { } sent && now.ShowsAs(sent));
        return copy;
    }

    private T Take(Query<T> query, T read)
    {
        // Drawn first while another record is read, the one before is only standing in for it.
        (_copy, _from, _question, _held) = (read, read, query.IsPlaceholder ? null : query.Question, StoredFields.OfAny(read));
        (_sent, _own, _changedMeanwhile) = (null, null, false);
        return read;
    }

    // A delete beside the form is judged by the copy the reader sees, which the query may have been read again behind.
    ShownPlace? IShownForm.Over(Type aggregate, object key) =>
        _query is { } query ? ShownVersions.OfRequest(query, _copy, aggregate, key) : null;

    // The page's submit. While it runs what the query reads may be its own save already, so it is looked at once it ends.
    // Accepted, what the copy holds is what was saved.
    private async Task Submitted(Func<T, Task> submit, T copy, EditContext? fields)
    {
        var (known, sent, edits, before) = (_query?.Data, StoredFields.OfAny(copy), fields?.Edits ?? 0, SavedRequests.VersionOf(copy));
        _submitting = true;
        try
        {
            await submit(copy).ConfigureAwait(false);

            if (!ReferenceEquals(copy, _copy))
            {
                return;
            }

            // A request's entry says that it saved it: a handler that ended well without may have met a refusal itself.
            var version = SavedRequests.VersionOf(copy);
            if (copy is IStoredFields && version == before)
            {
                _sent = sent;
                return;
            }

            (_held, _sent, _from, _changedMeanwhile) = (sent, null, known ?? _from, false);
            _own = new OwnSave(version, fields, edits);
        }
        finally
        {
            _submitting = false;
        }
    }

    private void Reload()
    {
        if (_query is { Data: { } read } query)
        {
            Take(query, read);
        }
    }

    // A save of the form's own: the version it was stored at, where the entry said one, and the reader's edits as it was sent.
    private sealed record OwnSave(RowVersion? Version, EditContext? Fields, int Edits)
    {
        // Whether the query read it before the save.
        internal bool IsAfter(T read) => Version is { } saved && read is IStoredFields fields && fields.Version < saved;

        // Whether what the query read is the save, and not one of somebody else's after it.
        internal bool IsIn(T read) => Version is not { } saved || (read is IStoredFields fields && fields.Version == saved);

        // Whether what the save stored takes the copy's place: it holds more than was sent (a new row's id, a rounded number),
        // or the copy cannot be saved again, and the reader has changed nothing since that the server knows of.
        internal bool Replaces(T copy, T read, StoredFields sent) =>
            (Fields?.Edits ?? 0) == Edits
            && !(StoredFields.OfAny(read).ShowsAs(sent)
                 && (copy as IStoredFields)?.Version == (read as IStoredFields)?.Version);
    }

    private static Component DefaultFailed(Exception thrown) =>
        Div.Role(AriaRole.Alert)[
            Refusal.Of<RowMissing>(thrown) is not null
                ? RaskStrings.Get(RaskString.EditorNotFound, "It is not there any more.")
                : Refusal.Told(thrown, "a form's query")
        ];

    private static Component DefaultChanged(Action reload) =>
        Div.Role(AriaRole.Status)[
            RaskStrings.Get(RaskString.FormChangedMeanwhile, "Someone changed this meanwhile."),
            " ",
            Button.Type(ButtonType.Button).OnClick(() => reload())[RaskStrings.Get(RaskString.FormReload, "Reload")]
        ];
}
