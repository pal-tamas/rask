using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rask.Core.Components;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Wire;

namespace Rask;

/// <summary>
///     An aggregate's editor over the list that draws it, at the list's own addresses: <c>/drivers/new</c> for a record
///     not yet saved, <c>/drivers/7/edit</c> for a stored one. Made by the aggregate's generated
///     <c>Driver.Editor(saved: d =&gt; …, deleted: () =&gt; …)</c>, never by hand.
/// </summary>
/// <remarks>
///     <code>
///     Ui.Button.Primary.Href(Routes.DriversPage().New())["New driver"]
///     Ui.RowActions.Edit(Routes.DriversPage().Edit(driver.Id))
///     Driver.Editor(saved: d =&gt; Toast.Success($"{d.Name} saved.")).Flyout()[f =&gt; [
///         Ui.Input.Bind(() =&gt; f.Name).Label("Name"),
///         Ui.FormButtons.Back(Routes.DriversPage())
///     ]]
///     </code>
///     <para>
///     The fields are written once, over the model the generated <c>Create</c> and <c>Update</c> share
///     (<c>DriverInput</c>): the address picks the form — <c>Form.For(Driver.Create)</c> at <c>/new</c>,
///     <c>Form.For(Driver.Update, id)</c> at <c>/{id}/edit</c>. An aggregate whose two take different fields writes both:
///     <c>.New(Form.For(Driver.Register)[…]).Edit(id =&gt; Form.For(Driver.Change, id)[…])</c>.
///     </para>
///     <para>
///     The heading is the aggregate's name — "New driver", "Edit driver", "Új sofőr", "Sofőr módosítása" — and
///     <see cref="Heading" /> says another. A stored record of an aggregate that can be deleted has a Delete when the
///     reader may delete it: tried first (its <c>DeletionRules()</c>), asked, then deleted. A save and a delete close the
///     editor and say nothing; <c>saved:</c> (handed the saved aggregate) and <c>deleted:</c> say what the app wants said.
///     An id no row has, or one the aggregate cannot read, answers 404 with the app's not-found page.
///     </para>
///     <para>
///     The cross, Escape, a press outside, a save and a delete go to the list with its query as the reader left it, in the
///     editor's place in the history; Back closes it the same way. Not a Flux component: an addition the owner approved
///     (2026-12-07, R6a), made of <see cref="UiDialog" /> — a centred box, or with <see cref="Flyout" /> Flux's flyout
///     from the right, as wide as the screen allows.
///     </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate edited.</typeparam>
/// <typeparam name="TId">Its id.</typeparam>
/// <typeparam name="TInput">The model its generated <c>Create</c> and <c>Update</c> share: the fields.</typeparam>
[SkipFactory]
public sealed class UiAggregateEditor<TAggregate, TId,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInput> : Component, IOperationFormHost
    where TAggregate : class
    where TId : notnull
    where TInput : class
{
    // A small form's box; a form with rows of its own is a sheet from the right, as wide as the screen allows.
    private const string Box = "[:where(&)]:w-full sm:min-w-[28rem]";

    private const string Sheet = "[:where(&)]:w-full md:w-[min(84rem,100vw)]";

    private UiAggregateEditorWiring<TAggregate, TId, TInput> _wiring = null!;
    private Func<TInput, IEnumerable<Component?>>? _fields;
    private Component? _new;
    private Func<TId, Component?>? _edit;
    private string? _heading;
    private bool _flyout;
    private string? _class;
    private string? _confirmLeave;
    private Action<TInput>? _starting;
    private IReadOnlyList<FieldFailure> _refused = [];
    private string? _refusedFor;

    internal UiAggregateEditor()
    {
    }

    /// <summary>
    ///     The fields, written once over the model the generated <c>Create</c> and <c>Update</c> share:
    ///     <c>[f =&gt; [Ui.Input.Bind(() =&gt; f.Name).Label("Name"), Ui.FormButtons.Back(Routes.DriversPage())]]</c>.
    /// </summary>
    /// <param name="fields">The form's content over its model.</param>
    public UiAggregateEditor<TAggregate, TId, TInput> this[Func<TInput, IEnumerable<Component?>> fields]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(fields);
            _fields = fields;
            return this;
        }
    }

    /// <summary>The heading in place of the aggregate's name: <c>.Heading("Új jármű")</c>.</summary>
    /// <param name="heading">The heading; null keeps the aggregate's name.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> Heading(string? heading)
    {
        _heading = heading;
        return this;
    }

    /// <summary>Opens it as a sheet from the right, as wide as the screen allows, for a form with rows of its own.</summary>
    /// <param name="flyout">Whether it is a sheet; a centred box when false.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> Flyout(bool flyout = true)
    {
        _flyout = flyout;
        return this;
    }

    /// <summary>Classes for the dialog, added to its own; null and blank parts left out.</summary>
    /// <param name="parts">The class names, in order.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> Class(params ReadOnlySpan<string?> parts)
    {
        _class = BuilderRuntime.JoinClasses(parts);
        return this;
    }

    /// <summary>Asks before the reader leaves the form changed and not saved: <c>.ConfirmLeave("Leave without saving?")</c>.</summary>
    /// <remarks>The cross and Escape ask it; the form's Cancel (<c>Ui.FormButtons</c>) discards without asking.</remarks>
    /// <param name="message">The question asked.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> ConfirmLeave(string? message)
    {
        _confirmLeave = message;
        return this;
    }

    /// <summary>What the form starts with, set on the model before it is first drawn: <c>.Starting(m =&gt; m.Pistols = [new()])</c>.</summary>
    /// <param name="starting">Sets the starting values on the model, the stored values already read into it.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> Starting(Action<TInput> starting)
    {
        ArgumentNullException.ThrowIfNull(starting);
        _starting = starting;
        return this;
    }

    /// <summary>
    ///     The form of a record not yet saved, where the aggregate's create takes other fields than its update:
    ///     <c>.New(Form.For(Driver.Register)[f =&gt; …])</c>.
    /// </summary>
    /// <param name="form">The form drawn at <c>/new</c>.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> New(Component form)
    {
        ArgumentNullException.ThrowIfNull(form);
        _new = form;
        return this;
    }

    /// <summary>
    ///     The form of a stored record, where the aggregate's update takes other fields than its create:
    ///     <c>.Edit(id =&gt; Form.For(Driver.Change, id)[f =&gt; …])</c>.
    /// </summary>
    /// <param name="form">The form drawn at <c>/{id}/edit</c>, given the record's id.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> Edit(Func<TId, Component?> form)
    {
        ArgumentNullException.ThrowIfNull(form);
        _edit = form;
        return this;
    }

    /// <inheritdoc />
    Component? IOperationFormHost.Missing =>
        Ui.Callout.Warning.Role("alert").Id("editor-missing").Text(RaskStrings.Get(RaskString.EditorNotFound, "It is not there any more."));

    /// <inheritdoc />
    async Task IOperationFormHost.Saved(object? saved)
    {
        // An entry that hands nothing back saved the record its id names: read only when saved: wants it.
        if (_wiring.Saved is { } said
            && (saved as TAggregate ?? (saved is TId id ? await _wiring.Stored(id, CancellationToken).ConfigureAwait(false) : null)) is { } aggregate)
        {
            said(aggregate);
        }

        Close();
    }

    // Set by UiAggregateEditors.Of each render: what was refused stays across renders, the steps are written again.
    internal void Wire(UiAggregateEditorWiring<TAggregate, TId, TInput> wiring)
    {
        _wiring = wiring;
        _fields = null;
        _new = null;
        _edit = null;
        _heading = null;
        _flyout = false;
        _class = null;
        _confirmLeave = null;
        _starting = null;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        // The address opens and closes it, so it renders again whenever the address moves.
        LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();
        var address = UiTableAddress.Route() is { } route ? EditorRoutes.Read(route) : default;
        if (!address.Open && address.Page is { } page && !EditorRoutes.Has(page))
        {
            throw new InvalidOperationException(
                $"{typeof(TAggregate).Name}.Editor(…) is drawn on {page.Name}, which has no /new and /{{id}}/edit addresses: " +
                $"call {typeof(TAggregate).Name}.Editor(…) in {page.Name}'s own code, not in a component it draws — the " +
                "routes generator registers the editor's addresses for the page that calls it.");
        }

        if (!string.Equals(address.Editing, _refusedFor, StringComparison.Ordinal))
        {
            _refused = [];
        }

        return Ui.Dialog.Key("ui-aggregate-editor").Flyout(_flyout).Class(_flyout ? Sheet : Box, _class)
            .Heading(address.Open ? _heading ?? HeadingOf(address.Editing) : null)
            .Open(address.Open).OnClose(Close)[
                address.Open ? Body(address.Editing) : null
            ];
    }

    // The form reports to the editor it is in, found in its context.
    private Component Body(string? editing)
    {
        if (editing is null)
        {
            return Context.Provide<IOperationFormHost>(this)[NewForm()];
        }

        var id = _wiring.Id(editing);
        return Context.Provide<IOperationFormHost>(this)[
            EditForm(id),
            Refusals(),
            DeleteButton()
        ];
    }

    private Component NewForm()
    {
        if (_new is { } form)
        {
            return form;
        }

        if (_wiring.Create is not { } create)
        {
            throw Unwritten("New(Form.For(…)[…])");
        }

        return Looked(create())[_fields ?? throw Unwritten("New(Form.For(…)[…])")];
    }

    private Component? EditForm(TId id)
    {
        var form = _edit is { } edit
            ? edit(id)
            : _wiring.Update is { } update
                ? Looked(update(id))[_fields ?? throw Unwritten("Edit(id => Form.For(…, id)[…])")]
                : throw Unwritten("Edit(id => Form.For(…, id)[…])");

        // Read for the first time, an id no row has is the address's 404, as Find(id) is a page's.
        if (form is IOperationFormGone opened)
        {
            opened.Gone = () => _wiring.Missing(id);
        }

        return form;
    }

    private OperationForm<TInput> Looked(OperationForm<TInput> form)
    {
        if (_confirmLeave is { } question)
        {
            form.ConfirmLeave(question);
        }

        if (_starting is { } starting)
        {
            form.Starting(starting);
        }

        return form;
    }

    private InvalidOperationException Unwritten(string step) =>
        new($"{typeof(TAggregate).Name}'s create and update take different fields, so its editor has no form of its own to " +
            $"draw: write .{step} on {typeof(TAggregate).Name}.Editor(…).");

    // "New driver" / "Edit driver", "Új sofőr" / "Sofőr módosítása": the catalog's words over the aggregate's name.
    private string HeadingOf(string? editing)
    {
        var name = Lowered(_wiring.Name);
        var heading = editing is null
            ? RaskStrings.Get(RaskString.EditorNew, "New {0}", name)
            : RaskStrings.Get(RaskString.EditorEdit, "Edit {0}", name);
        return heading.Length == 0 ? heading : char.ToUpper(heading[0], CultureInfo.CurrentCulture) + heading[1..];
    }

    // Lowered as it runs inside a sentence, unless it opens with an abbreviation (VIN).
    private static string Lowered(string name) =>
        name.Length > 1 && char.IsUpper(name[1]) ? name : name.ToLower(CultureInfo.CurrentCulture);

    private Component? Refusals() =>
        _refused.Count == 0
            ? null
            : Ui.Callout.Danger.Role("alert").Id("editor-delete-refused").Class("mt-6")[
                _refused.Select(static (failure, at) => P.Key(at)[failure.Message])
            ];

    private Component? DeleteButton() =>
        _wiring.Delete is null || !_wiring.MayDelete()
            ? null
            : Div.Class("mt-6 flex")[
                Ui.Button.Danger.Id("editor-delete").OnClick(DeleteAsync)[RaskStrings.Get(RaskString.EditorDelete, "Delete")]
            ];

    private async Task DeleteAsync()
    {
        if (EditorRoutes.Read(Navigator.RequireCurrent().Route) is not { Open: true, Editing: { } editing }
            || _wiring.Check is not { } check || _wiring.Delete is not { } delete)
        {
            return;
        }

        var id = _wiring.Id(editing);
        var refused = await check(id, CancellationToken).ConfigureAwait(false);
        if (refused.Count > 0)
        {
            (_refused, _refusedFor) = (refused, editing);
            return;
        }

        if (!await Ui.Confirm.Ask(RaskStrings.Get(RaskString.EditorDeleteQuestion, "Delete it? This cannot be undone.")).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await delete(id, CancellationToken).ConfigureAwait(false);
        }
        catch (Exception refusal) when (refusal is Conflict or UnprocessableContent or NotFound)
        {
            // Refused between the try and the confirm — deleted, closed or changed by somebody else meanwhile: said
            // where the try's refusals are, and the editor stays open.
            (_refused, _refusedFor) = (((IFieldFailures)refusal).Failures, editing);
            return;
        }

        _wiring.Deleted?.Invoke();
        Close();
    }

    // Closed — the cross, Escape, a press outside, a save, a delete — the list stands at its address with the query the
    // editor's address kept, in the editor's place; unless Back already went there.
    private void Close()
    {
        var route = Navigator.RequireCurrent().Route;
        if (EditorRoutes.Read(route) is { Open: true } address)
        {
            new RouteUrl(address.List, RouteUrl.Changed(route.Query, []), address.Page).Go().Replacing();
        }
    }
}

/// <summary>What an aggregate's generated <c>Editor(…)</c> hands its editor. Not an API to write against.</summary>
/// <typeparam name="TAggregate">The aggregate edited.</typeparam>
/// <typeparam name="TId">Its id.</typeparam>
/// <typeparam name="TInput">The model its create and update share, or <see cref="object" /> when they share none.</typeparam>
/// <param name="name">The aggregate's name, as the heading says it: its <c>[DisplayName]</c>, else its type name in words.</param>
/// <param name="id">Reads the address's id, throwing the aggregate's <c>NotFound</c> for one it cannot read.</param>
/// <param name="missing">What an id no row has throws: the aggregate's <c>NotFound</c>.</param>
/// <param name="stored">Reads the aggregate as it is stored now, for a save whose entry hands it not back.</param>
/// <param name="create">The form of the generated create over the shared model, or null.</param>
/// <param name="update">The form of the generated update over the shared model, or null.</param>
/// <param name="check">What deleting the record would be refused for, or null for an aggregate that cannot be deleted.</param>
/// <param name="delete">Deletes the record, or null for an aggregate that cannot be deleted.</param>
/// <param name="mayDelete">Whether the signed-in principal may delete it.</param>
/// <param name="saved">What runs once a form has saved, handed the saved aggregate.</param>
/// <param name="deleted">What runs once the record is deleted.</param>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class UiAggregateEditorWiring<TAggregate, TId,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInput>(
    string name,
    Func<string, TId> id,
    Func<TId, Exception> missing,
    Func<TId, CancellationToken, Task<TAggregate>> stored,
    Func<OperationForm<TInput>>? create,
    Func<TId, OperationForm<TInput>>? update,
    Func<TId, CancellationToken, Task<IReadOnlyList<FieldFailure>>>? check,
    Func<TId, CancellationToken, Task>? delete,
    Func<bool> mayDelete,
    Action<TAggregate>? saved,
    Action? deleted)
    where TAggregate : class
    where TId : notnull
    where TInput : class
{
    internal string Name { get; } = name;

    internal Func<string, TId> Id { get; } = id;

    internal Func<TId, Exception> Missing { get; } = missing;

    internal Func<TId, CancellationToken, Task<TAggregate>> Stored { get; } = stored;

    internal Func<OperationForm<TInput>>? Create { get; } = create;

    internal Func<TId, OperationForm<TInput>>? Update { get; } = update;

    internal Func<TId, CancellationToken, Task<IReadOnlyList<FieldFailure>>>? Check { get; } = check;

    internal Func<TId, CancellationToken, Task>? Delete { get; } = delete;

    internal Func<bool> MayDelete { get; } = mayDelete;

    internal Action<TAggregate>? Saved { get; } = saved;

    internal Action? Deleted { get; } = deleted;
}

/// <summary>Makes an aggregate's editor for its generated <c>Editor(…)</c>. Not an API to write against.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class UiAggregateEditors
{
    /// <summary>The editor, kept across renders where it stands, as a chain entry is.</summary>
    /// <typeparam name="TAggregate">The aggregate edited.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <typeparam name="TInput">The model its create and update share.</typeparam>
    /// <param name="wiring">What the generated code hands it.</param>
    /// <returns>The editor; its fields go in its indexer.</returns>
    public static UiAggregateEditor<TAggregate, TId, TInput> Of<TAggregate, TId,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInput>(
        UiAggregateEditorWiring<TAggregate, TId, TInput> wiring)
        where TAggregate : class
        where TId : notnull
        where TInput : class
    {
        ArgumentNullException.ThrowIfNull(wiring);
        var editor = LiveRenderContext.Walking is { } context
            ? context.GetOrCreateEntry(
                static _ => new UiAggregateEditor<TAggregate, TId, TInput>(), static (_, _) => { }, 0UL, hasLifecycle: true,
                copy: static (_, _, _) => { })
            : new UiAggregateEditor<TAggregate, TId, TInput>();
        editor.Wire(wiring);
        return editor;
    }
}
