using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Core.Forms;

/// <summary>
///     A form over what a query reads — <c>Form.Model(Model).OnSubmit(r =&gt; Company.Update(Id, r))[r =&gt; […]]</c> with
///     <c>Query&lt;Company.UpdateRequest&gt; Model =&gt; Query(() =&gt; Company.UpdateRequest.Of(Id))</c> — editing a working
///     copy of it.
/// </summary>
/// <remarks>
///     <para>
///         The query's first answer is the copy. A re-read is taken in silently while the reader has changed nothing in
///         it; once they have, what they typed is kept and <see cref="ChangedMeanwhile" /> is drawn above the fields,
///         handed the reload that drops the input for the record as it is stored now. The submit is handed the copy, and
///         a save made since it was read is still refused as stale when it is submitted anyway.
///     </para>
///     <para>
///         Until the query has answered the form draws <see cref="Loading" />, and a query that failed draws
///         <see cref="Failed" /> — nothing, unless given. The kit's <c>Ui.Form.Model(query)</c> is this form with its
///         own look in those places.
///     </para>
/// </remarks>
/// <typeparam name="T">What the query reads: the form's model.</typeparam>
[SkipFactory]
public sealed partial class QueryForm<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T> : Component
    where T : class
{
    private Query<T>? _query;
    private Func<T, Task>? _submit;
    private Func<T, IEnumerable<Component?>> _body = static _ => [];
    private string? _confirmLeave;
    private Component? _loading;
    private Func<Exception, Component?>? _failed;
    private Func<Action, Component?> _changed = DefaultChanged;

    // The copy the form edits, and the answer of the query it was taken from.
    private T? _copy;
    private T? _from;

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

    /// <summary>What stands in for the form when the query failed: <c>.Failed(e =&gt; P[e.Message])</c>. Nothing by default.</summary>
    /// <param name="failed">The stand-in, given what the query threw.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> Failed(Func<Exception, Component?> failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        _failed = failed;
        return this;
    }

    /// <summary>
    ///     What is drawn above the fields once the query read the record afresh while the reader had changed the copy:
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

        form._query = query;
        return form;
    }

    /// <summary>Asks before the reader leaves the form changed and not saved, as a hand form's <c>.ConfirmLeave("…")</c> does.</summary>
    /// <param name="message">The question asked; null asks nothing.</param>
    /// <returns>The same form.</returns>
    public QueryForm<T> ConfirmLeave(string? message)
    {
        _confirmLeave = message;
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (_query?.Data is not { } read)
        {
            return _query is { IsError: true, Error: { } error } && _failed is { } failed ? failed(error) : _loading;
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

        var copy = _copy;
        var form = Form.Model(copy);
        if (_submit is { } submit)
        {
            form = form.OnSubmit(submit);
        }

        if (_confirmLeave is not null)
        {
            form = form.ConfirmLeave(_confirmLeave);
        }

        // Built in the form's own walk, as its children are, so what they hold lives as long as the form does.
        return form[_ => changed ? [_changed(Reload), .. _body(copy)] : _body(copy)];
    }

    // Whether the reader has changed a field of the copy, or added, removed or brought back a row of it: then a re-read
    // does not write over their work.
    private static bool Edited(T copy) =>
        copy is IRowEdits { HasRowEdits: true } || LiveRenderContext.CurrentSync?.GetOrCreateEditContext(copy) is { AnyModified: true };

    private void Reload()
    {
        if (_query?.Data is { } read)
        {
            (_copy, _from) = (read, read);
        }
    }

    private static Component DefaultChanged(Action reload) =>
        Div.Role(AriaRole.Status)[
            RaskStrings.Get(RaskString.FormChangedMeanwhile, "Someone changed this meanwhile."),
            " ",
            Button.Type(ButtonType.Button).OnClick(() => reload())[RaskStrings.Get(RaskString.FormReload, "Reload")]
        ];
}
