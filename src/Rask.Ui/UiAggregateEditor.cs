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
///     reader may delete it: tried first (its <c>Deleting()</c>), asked under the heading "Delete driver"
///     ("Sofőr törlése"), then deleted — unless somebody changed a field the form shows, which the reader is told once
///     before the next press deletes it. A save and a delete close the editor and say so in a toast — "Driver saved.",
///     "Driver deleted." ("Sofőr sikeresen mentve.", "Sofőr sikeresen törölve.") — unless the app hands
///     <c>saved:</c> (handed the saved aggregate) or <c>deleted:</c>, which say what the app wants said in its place.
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
    private bool _asksBeforeLeaving = true;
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

    /// <summary>
    ///     Turns off the question the editor's form asks by default before the reader loses what they changed:
    ///     <c>.ConfirmLeave(false)</c>.
    /// </summary>
    /// <param name="asks">False to leave the form unguarded.</param>
    /// <returns>The same editor.</returns>
    public UiAggregateEditor<TAggregate, TId, TInput> ConfirmLeave(bool asks)
    {
        _asksBeforeLeaving = asks;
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
        if (_wiring.Saved is not { } said)
        {
            // "Tank saved.", "Tartály sikeresen mentve.": the catalog's words over the aggregate's name.
            Toast.Success(Sentence(RaskStrings.Get(RaskString.EditorSaved, "{0} saved.", Named)));
        }
        else if ((saved as TAggregate ?? (saved is TId id ? await _wiring.Stored(id, CancellationToken).ConfigureAwait(false) : null)) is { } aggregate)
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
        _asksBeforeLeaving = true;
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
        Component? form;
        if (_edit is { } edit)
        {
            form = edit(id);
        }
        else
        {
            var update = _wiring.Update ?? throw Unwritten("Edit(id => Form.For(…, id)[…])");
            form = Looked(update(id))[_fields ?? throw Unwritten("Edit(id => Form.For(…, id)[…])")];
        }

        // Read for the first time, an id no row has is the address's 404, as Find(id) is a page's.
        if (form is IOperationFormGone opened)
        {
            opened.Gone = () => _wiring.Missing(id);
        }

        return form;
    }

    private OperationForm<TInput> Looked(OperationForm<TInput> form)
    {
        if ((_confirmLeave ?? (_asksBeforeLeaving ? RaskStrings.Get(RaskString.ConfirmLeaveQuestion, "Leave without saving?") : null)) is { } question)
        {
            form.ConfirmLeave(question);
        }

        if (_starting is { } starting)
        {
            form.Starting(starting);
        }

        return form;
    }

    private static InvalidOperationException Unwritten(string step) =>
        new($"{typeof(TAggregate).Name}'s create and update take different fields, so its editor has no form of its own to " +
            $"draw: write .{step} on {typeof(TAggregate).Name}.Editor(…).");

    // "New driver" / "Edit driver", "Új sofőr" / "Sofőr módosítása": the catalog's words over the aggregate's name.
    private string HeadingOf(string? editing) =>
        Sentence(editing is null
            ? RaskStrings.Get(RaskString.EditorNew, "New {0}", Named)
            : RaskStrings.Get(RaskString.EditorEdit, "Edit {0}", Named));

    // The catalog's words over the aggregate's name (lowered inside the sentence), its first letter raised.
    private static string Sentence(string said) =>
        said.Length == 0 ? said : char.ToUpper(said[0], CultureInfo.CurrentCulture) + said[1..];

    private string Named => Lowered(_wiring.Name);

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

        _refused = [];
        var id = _wiring.Id(editing);
        var refused = await check(id, CancellationToken).ConfigureAwait(false);
        if (refused.Count > 0)
        {
            (_refused, _refusedFor) = (refused, editing);
            return;
        }

        // "Delete tank", "Tartály törlése" over the catalog's question.
        if (!await Ui.Confirm.Heading(Sentence(RaskStrings.Get(RaskString.EditorDeleteHeading, "Delete {0}", Named)))
                .Ask(RaskStrings.Get(RaskString.EditorDeleteQuestion, "Delete it? This cannot be undone.")).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await delete(id, CancellationToken).ConfigureAwait(false);
        }
        catch (Exception refusal) when (refusal is Conflict or UnprocessableContent or NotFound
                                        && !(refusal is Stale { Reread: true } && Toast.IsDrawn))
        {
            // Refused between the try and the confirm — deleted or closed by somebody else meanwhile: said where the try's
            // refusals are, and the editor stays open. A record changed since the form showed it is told as the form's own
            // save tells it, in the toast that offers the reload; the next press deletes it.
            (_refused, _refusedFor) = (((IFieldFailures)refusal).Failures, editing);
            return;
        }

        if (_wiring.Deleted is { } deleted)
        {
            deleted();
        }
        else
        {
            Toast.Success(Sentence(RaskStrings.Get(RaskString.EditorDeleted, "{0} deleted.", Named)));
        }

        Close();
    }

    // Closed — the cross, Escape, a press outside, a save, a delete — the list stands at its address with the query the
    // editor's address kept, in the editor's place; unless Back already went there.
    private static void Close()
    {
        var route = Navigator.RequireCurrent().Route;
        if (EditorRoutes.Read(route) is { Open: true } address)
        {
            new RouteUrl(address.List, RouteUrl.Changed(route.Query, []), address.Page).Go().Replacing();
        }
    }
}
