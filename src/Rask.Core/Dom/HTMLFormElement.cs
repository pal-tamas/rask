using System.Diagnostics.CodeAnalysis;
using System.Text;
using Rask.Core.Components;
using Rask.Core.Diagnostics;
using Rask.Core.Forms;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Wire;

namespace Rask.Core;

// TModel is DAM-annotated because the form reflects over the model's public properties: a rule's problem is placed by
// walking its path (Lines[2].Quantity), a field's shape is read off its property. Without it the trimmer removes them from a
// published WebAssembly build and a problem lands under no field, silently. ComponentFactoryGenerator repeats it on every
// declaration it emits.
/// <summary>
///     A form over an object you own. Its controls are bound to the object's properties; a submit that passes every
///     rule hands the object, filled in, to <c>OnSubmit</c>. The page never navigates, so there is no <c>action</c> to set.
/// </summary>
/// <remarks>
///     <para><b>When a value is written</b></para>
///     <para>
///         A bound control waits for the next action. Typing sends nothing; a press, a submit or a link sends everything
///         entered first, then runs the action, so a handler never reads an object that has not heard what was typed.
///         A step after <c>Bind</c> says otherwise:
///     </para>
///     <list type="table">
///         <listheader><term>Step</term><description>Writes the object and runs the rules</description></listheader>
///         <item><term>none</term>
///             <description>with the next action; at once for a <c>[QueryParam]</c> of the page in a form with no submit</description></item>
///         <item><term><c>.Live()</c></term>
///             <description>while the reader types, 150 ms after the last key; at once for a box or a select</description></item>
///         <item><term><c>.Debounce(300.Milliseconds)</c></term>
///             <description>while the reader types, after that pause</description></item>
///         <item><term><c>.Blur()</c></term><description>as the field is left</description></item>
///     </list>
///     <para>Say <c>.Live()</c> on what the page draws while the reader is still in the form: a count, a total, a filter.</para>
///     <para>
///         What <c>Bind</c> reads from the property, and what the field says when it cannot read what was typed, is on
///         <see href="https://rask.sh/docs/form-binding/">Binding</see>.
///     </para>
///     <para><b>Rules</b></para>
///     <para>
///         A rule of one field is <c>.Validate(…)</c> on its control: the value in, the messages that refuse it out. A rule
///         over several fields is <c>.Validate(…)</c> on the form. Either may be <c>async</c>. A submit runs them all: valid
///         goes to <see cref="OnSubmit" />, invalid to <see cref="OnInvalidSubmit" />. A model that is <c>IRules</c> is asked
///         too, as <see href="https://rask.sh/docs/validation/">validation</see> says. When each rule runs, and what
///         a second <c>.Validate(…)</c> does, is on <see href="https://rask.sh/docs/form-rules/">form rules</see>.
///     </para>
///     <para><b>Where the messages are drawn</b></para>
///     <para>
///         <c>Validation.Message</c> draws what one field is refused with; <c>Validation.Summary</c> draws every message of the
///         form, a rule of the form's own among them, with an empty <c>Field</c>. Both take the markup you write as their
///         <c>Template</c>, and draw nothing while there is nothing to say. A message that nothing in the form draws is
///         said by the form itself, at its end, with the field's name, so a submit is never refused without a word.
///     </para>
///     <para><b>While it is being saved</b></para>
///     <para>
///         A form takes one submit at a time. Until the handler has returned its submit buttons are disabled and its text
///         fields read-only, so a double click saves once. The fields stay in what is sent. A plain button's <c>OnClick</c>
///         is not held: a write that must not run twice belongs in a form.
///     </para>
///     <para>
///         Give the form a function for its children and it is called with the model: <c>[r =&gt; [Input.Bind(() =&gt; r.Name)]]</c>.
///         One of two parameters is handed the state of the submit too, <c>[(r, submit) =&gt; …]</c>: <c>submit.Submitting</c>
///         while the handler runs, <c>submit.Error</c> for what the last one threw. Only an <c>async</c> handler can be seen in
///         that state.
///     </para>
///     <para><b>When the handler throws</b></para>
///     <para>
///         The form tells the reader by itself: an error toast, "The save failed. Please try again.", in the reader's
///         language. What they typed stays in the fields and the next press submits again. A form that draws a
///         <c>Validation.Summary</c> says the sentence there and raises no toast. The exception's own text is never shown,
///         except in Development, which adds its type and message. It is logged as an error. A cancelled save says nothing.
///     </para>
///     <para>
///         To say something else, catch it in the handler: what the handler catches never reaches the form. An exception that
///         names the fields it is about, the store refusing a duplicate, is no failure: its messages are shown under those
///         fields (<see href="https://rask.sh/docs/refusals/">refusals</see>).
///     </para>
///     <para><b>Other forms</b></para>
///     <para>
///         <c>Form.Model(query)</c> edits a working copy of what a query reads, and says when the record changed meanwhile;
///         a form over an aggregate's method is on <see href="https://rask.sh/docs/requests/">forms over an aggregate</see>.
///         <c>ConfirmLeave</c> asks before the reader walks away from what they typed.
///         <c>.Context(…)</c> hands the form an <see cref="Rask.Core.Forms.EditContext" /> of your own.
///     </para>
///     <para><b>Without script</b></para>
///     <para>
///         On a server host a form also works in a browser that runs no script. The browser posts it, the page is opened again for the reader, the same rules run and the
///         same handler. You write nothing for it. Saved, the reader is sent to where the handler went, or to the same page; refused, the page comes back with the
///         messages and what was typed, but never a password.
///     </para>
///     <para>
///         A form with a file, one in a row of a table or a list, and one whose button asks first need the script: nothing of them runs without it, and the reader is
///         told so. A handler that asks the browser something ends there.
///     </para>
///     <para>
///         A form is taken once by one running app, however often it is sent. Two servers behind one address, or a restart between two presses, can take it twice. What
///         must never happen twice, an order or a payment, needs a rule in the database, such as a unique index.
///     </para>
///     <para><b>To try</b></para>
///     <code source="FormSubmitStateDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingTypedDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingMultiDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingTextareaDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingNullableDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingClearDefaultDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingAfterBindDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingAfterBindAsyncDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="BindingManualDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FormControlsInputDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FormControlsTextareaDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FormControlsSelectDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FloatingLabelsDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="ValidationSummaryDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FormConfirmDemo.cs">https://rask.sh/docs/forms/</code>
///     <code source="FormConfirmLeaveDemo.cs">https://rask.sh/docs/forms/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading the object while the reader types and finding it empty: the control waits. Say <c>.Live()</c> on it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class SignUp : Component
/// {
///     private readonly Account _account = new();
///     private string _done = "";
///
///     protected override Component? Render() =>
///         Form.Model(_account).OnSubmit(Save)[
///             Input.Bind(() => _account.Name).Validate(name => name.Length >= 3 ? [] : ["At least 3 characters."]),
///             Validation.Message.Template(errors => Div[errors[0]]).For(() => _account.Name),
///             Button.Type(ButtonType.Submit)["Sign up"],
///             P[_done]
///         ];
///
///     private void Save(Account account) => _done = $"Welcome, {account.Name}.";
///
///     private sealed class Account
///     {
///         public string Name { get; set; } = "";
///     }
/// }
///     ]]></code>
/// </example>
/// <example>
///     <para>
///         A rule over two fields is on the form, and its message is the form's own, so a summary draws it. The children
///         are a function of the order and of the submit, to draw it while it runs:
///     </para>
///     <code><![CDATA[
/// public sealed partial class Checkout : Component
/// {
///     private readonly Order _order = new();
///
///     protected override Component? Render() =>
///         Form.Model(_order)
///             .OnSubmit(Place)
///             .Validate(o => o.Express && o.Note.Length == 0 ? ["Say why it is express."] : [])[(o, submit) => [
///                 Input.Bind(() => o.Express),
///                 Input.Bind(() => o.Note),
///                 Validation.Summary.Template(entries => Ul[entries.Select(e => Li[e.Message])]),
///                 Button.Type(ButtonType.Submit).Disabled(submit.Submitting)[submit.Submitting ? "Placing…" : "Place order"]
///             ]];
///
///     private static async Task Place(Order order) => await Task.Delay(500);
///
///     private sealed class Order
///     {
///         public bool Express { get; set; }
///         public string Note { get; set; } = "";
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="forms" title="Forms" group="Forms" order="1" search="Forms in C#: binding, validation and submit"
///       description="Bind controls to your own object's properties, choose when each value is written, draw the messages and save on submit." />
public sealed partial class HTMLFormElement<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TModel>
    : HTMLFormElement, IGuardedForm, IPostedForm
{
    // Its submitting state is its own and re-renders it (StateHasChanged), unlike a plain tag.
    private protected override bool OwnsRenderHandle => true;

    private EditContext? _context;

    private Func<TModel, IEnumerable<Component?>>? _overModel;
    private Func<TModel, FormSubmit, IEnumerable<Component?>>? _overSubmit;
    private bool _submitting;
    private Exception? _submitError;

    // How many submits passed validation and ran their handler to the end. The browser decides that a
    // guarded form is unsaved (rask-hooks/leave.ts) and cannot know a save went through; this number changing
    // on the <form> is how it learns that it did.
    private int _acceptedSubmits;
    private int _begunSubmits;

    // What the reader chose in controls the page draws (ReaderEdits): how many such changes it has heard, and
    // how many of them an accepted submit carried. The browser raised no event for them, so while the two
    // differ the <form> says `data-rask-edited` and the guard counts it unsaved.
    private int _readerEdits;
    private int _savedReaderEdits;

    // Members the reader chose a value for through a control the page draws, with what each held when the form
    // opened (or was last saved): the form is changed while one holds another value.
    private readonly List<ChosenMember> _chosen = [];

    private TModel _model = default!;

    // The page over a list this form is drawn in, if any: a submit it takes closes it (EnterChildrenScope).
    private OverRoute? _over;





    /// <summary>
    ///     Called with the raw posted fields when the form has no handler for how its submit ended: no <c>OnSubmit</c> for a valid one, no
    ///     <c>OnInvalidSubmit</c> for an invalid one. Prefer <c>OnSubmit</c>, which hands you the typed model.
    /// </summary>
    // Calling it back is `OnAnySubmit?.Invoke(data)`, which hands back null when there is nothing to await.
    public Callback<FormData> OnAnySubmit { get; set; }

    // Pre-registers the form's EditContext with LiveRenderContext (creating it if needed) and
    // walks the model graph so descendant sub-objects also resolve to the same context. Without
    // this, a nested binding like Input.Bind(() => model.Address.Street) — whose acc.Target is
    // model.Address — would GetOrCreateEditContext(model.Address) at factory time and end up
    // writing field events into a separate empty EditContext, never reaching the validators
    // that self-registered into the form's context. Setter runs every render (generated factory
    // re-applies properties on cached instances), keeping the registration fresh when sub-
    // object references are swapped between renders.

    /// <summary>The model this form binds to. Every field inside it resolves against this object.</summary>
    public required TModel Model
    {
        get => _model;
        set
        {
            _model = value;
            if (value is not null && LiveRenderContext.CurrentSync is { } live)
            {
                var ctx = live.GetOrCreateEditContext(value);
                RegisterSubGraph(live, ctx, value);
            }
        }
    }

    /// <summary>Runs on submit when every field passes validation.</summary>
    [AutoCallback]
    public Callback<TModel> OnSubmit { get; set; }

    /// <summary>Runs on submit when validation fails, so the page can react rather than sit silent.</summary>
    [AutoCallback]
    public Callback<TModel> OnInvalidSubmit { get; set; }

    /// <summary>
    ///     Cross-field validation for the form as a whole. Messages attach to the model rather than to a
    ///     field, so they surface in Validation.Summary and any field-less Validation.Message.
    /// </summary>
    public Validator<TModel>? Validate { get; set; }


    /// <summary>
    ///     What it asks before the reader leaves the page with this form changed and not yet saved. A form over a model with an <c>OnSubmit</c> asks by itself,
    ///     "Leave without saving?" in the reader's language: <c>.ConfirmLeave("Leave the note?")</c> asks in words of its own, and <c>.ConfirmLeave(false)</c>
    ///     asks nothing.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A sign-in form, whose reader loses nothing by leaving, says <c>.ConfirmLeave(false)</c>. A form over a page's own address
    ///         (<c>Form.Model(this)</c>) and one with no <c>OnSubmit</c> save nothing, and ask only when told to.
    ///     </para>
    ///     <para>
    ///         The form counts as unsaved while something in it differs from what it opened with, or was last saved with. That is decided in the
    ///         browser, so it holds for a value that has not reached the server. It is clean again after a submit that passed validation and whose handler
    ///         returned, and unsaved again at the next edit. A submit the rules refuse, or a handler that throws, leaves it unsaved.
    ///     </para>
    ///     <list type="table">
    ///         <listheader><term>The reader…</term><description>What asks</description></listheader>
    ///         <item><term>follows a link inside the app, or the page navigates from script</term>
    ///             <description>this message: in the dialog <c>Rask.Ui</c> brings, or the browser's own <c>confirm</c> without a kit</description></item>
    ///         <item><term>presses Back or Forward</term>
    ///             <description>the same; staying puts the address and the history back</description></item>
    ///         <item><term>closes the tab, reloads, or follows a link out of the app</term>
    ///             <description>the browser's own prompt, whose text no page can set</description></item>
    ///         <item><term>closes the dialog the form is in</term>
    ///             <description>this message; staying keeps the dialog open with what was typed</description></item>
    ///     </list>
    ///     <para>
    ///         A navigation your own handler makes, <c>Go.To(…)</c> after a save, never asks. A value the reader chose in a control
    ///         the page draws itself, a list or a calendar, counts once the page has heard it, which is a round trip after the press.
    ///         A form that is no longer on the page guards nothing; with several guarded forms, the first unsaved one asks.
    ///     </para>
    /// </remarks>
    /// <example>
    ///     <code source="FormConfirmLeaveDemo.cs">// FormConfirmLeaveDemo.cs, running at https://rask.sh/docs/forms/</code>
    /// </example>
    public string? ConfirmLeave { get; set; }

    // Set to nothing, by .ConfirmLeave(false), it asks nothing; unset, a form that saves a model asks in the framework's words.
    private bool AsksToLeave => ConfirmLeave is { } said ? said.Length > 0 : OnSubmit.HasValue && _model is not null and not Component;


    /// <summary>
    ///     The validation context this form drives. Leave it unset and the form creates and owns one, which
    ///     is what almost every form wants; supply one to share validation state with something outside the
    ///     form, or to inspect it from the page.
    /// </summary>
    public EditContext? Context
    {
        get => _context;
        set
        {
            _context = value;
            // Pre-register the user-supplied context so sibling Input/Select/Textarea bound
            // factories — which run inside the same parent Render() pass, before this Form's
            // EnterChildrenScope pushes the scope — resolve to this exact instance through
            // LiveRenderContext.GetOrCreateEditContext(model). Walk the model graph so nested
            // bindings (acc.Target = a sub-object) also land on this context rather than
            // auto-creating a separate one keyed by the sub-object reference.
            if (value is not null && LiveRenderContext.CurrentSync is { } live)
            {
                live.RegisterEditContext(value);
                RegisterSubGraph(live, value, value.Model);
            }
        }
    }

    private static void RegisterSubGraph(LiveRenderContext live, EditContext ctx, object root)
    {
        foreach (var node in ctx.Reached().Where(node => !ReferenceEquals(node, root)))
        {
            live.RegisterEditContextForKey(node, ctx);
        }
    }

    /// <summary>
    ///     The form's content over its model, ending the chain: <c>Form.Model(order)[r =&gt; [Input.Bind(() =&gt; r.Note), Button["Save"]]]</c>.
    /// </summary>
    /// <remarks>
    ///     The function is kept, not called here: it runs as the form is drawn, each time, so what it builds keeps its
    ///     identity and its state from one drawing to the next.
    /// </remarks>
    /// <param name="children">The content, given the model.</param>
    public Component this[Func<TModel, IEnumerable<Component?>> children]
    {
        get
        {
            (_overModel, _overSubmit) = (children, null);
            return this;
        }
    }

    /// <summary>
    ///     The content over the model and how its submit is going:
    ///     <c>Form.Model(order)[(r, submit) =&gt; [Input.Bind(() =&gt; r.Note), Button.Disabled(submit.Submitting)["Save"]]]</c>.
    /// </summary>
    /// <param name="children">The content, given the model and what the submit is doing (see <see cref="FormSubmit" />).</param>
    public Component this[Func<TModel, FormSubmit, IEnumerable<Component?>> children]
    {
        get
        {
            (_overModel, _overSubmit) = (null, children);
            return this;
        }
    }

    // The form of an entry's request whose [Authorize] does not admit the signed-in user is drawn with every control in it
    // disabled, the submit among them: the entry would refuse the save anyway.
    //
    // The factory IS the children when one was given. Materialised the same way the IEnumerable indexer
    // does it, so a `yield`/LINQ body runs here rather than later during serialization.
    internal override Component?[]? ChildrenArray => RaskValidation.AsksWho(typeof(TModel)) ? null : base.ChildrenArray;

    protected override IEnumerable<Component?> RenderChildren()
    {
        if (RaskValidation.AsksWho(typeof(TModel)))
        {
            // Who is signed in changes with nothing of the page's told: drawn anew at every walk, so a role taken away shuts it.
            LiveRenderContext.CurrentSync?.MarkCurrentReadsAmbientState();
        }

        return RaskValidation.Admits(typeof(TModel)) ? Content() : [Markup.Fieldset.Disabled(true)[Content()]];
    }

    private IEnumerable<Component?> Content()
    {
        var built = _overModel is { } over ? over(_model) : _overSubmit?.Invoke(_model, new FormSubmit(_submitting, _submitError));
        if (built is null)
        {
            return base.RenderChildren();
        }

        return built is IReadOnlyCollection<Component?> ? built : built.ToArray();
    }

    // Last, so every part before it has drawn what it says: a form that has refused no submit has none.
    private protected override Component? AfterChildren =>
        EditContextScope.Current is { Refusals: > 0 } ? new UnsaidRefusal { Key = UnsaidRefusal.Name } : null;

    protected override IDisposable? EnterChildrenScope()
    {
        // Drawn in a page over its list ([Over<CompaniesPage>]): a submit it takes goes back to the list. Read as the
        // form is walked, since a submit runs outside any walk. A walk of the form alone (its own re-render) may not
        // see the page's context, and keeps what the full walk saw.
        if (ContextStack.TryGet(typeof(OverRoute), null, out var over) && over is OverRoute route)
        {
            _over = route;
        }

        var bound = Model is null && Context is null ? null : EditContextScope.Push(ResolveContext());

        // A form that asks before it is left says so to the walk: what is drawn in it tells it of the
        // reader's changes the browser raises no event for (ReaderEdits).
        return AsksToLeave && LiveRenderContext.CurrentSync is { } live ? ReaderEdits.Write(live, this, bound) : bound;
    }

    internal EditContext ResolveContext()
    {
        EditContext ctx;
        if (Context is not null)
        {
            ctx = Context;
        }
        else
        {
            if (Model is null)
            {
                // Defensive, and worth saying so: both of today's callers already gate on
                // `Model is not null || Context is not null`, so this cannot fire from a render — a Form
                // with neither is a plain <form>, deliberately. It is kept for the next caller, and
                // reworded because the old text ("Form requires Model or Context.") named neither the
                // form nor the API shape, and "Context" is ambiguous between the Context<T> component
                // and the EditContext this actually wants.
                throw new InvalidOperationException(
                    $"Form{Describe()} has neither a model nor an EditContext, so there is nothing for "
                    + "its fields to bind to. Open the chain with the model — Form.Model(model)[ … ] — "
                    + "or hand it an existing EditContext with Form.Model(model).Context(editContext)[ … ].");
            }

            ctx = LiveRenderContext.CurrentSync is { } live
                ? live.GetOrCreateEditContext(Model)
                : new EditContext(Model);
        }

        // A form over an entry's request asks as each field is left what the entry would refuse (BindTiming.Under).
        ctx.CommitsOnLeave = ctx.Model is IUnsetMembers;
        ctx.Submits = OnSubmit.HasValue || OnAnySubmit.HasValue;
        RegisterBuiltInValidators(ctx);

        // Whichever shape was given; null clears a prior registration so a re-render that drops the
        // validator does not leave a stale callback behind.
        ctx.RegisterFormValidator(Validate?.Rule);
        return ctx;
    }

    // The built-in rules, registered by the form itself: a store's (a unique index, a range that must not overlap) and the
    // model's own IRules.Rules(). A value's own rule is its value object's, run by the bound control.
    //
    // Registering on every render is deliberate and free — EditContext.AddValidator dedups by runtime
    // type, and each is asked whether it applies before anything is built, so a form over a plain model
    // allocates nothing here.
    private static void RegisterBuiltInValidators(EditContext ctx)
    {
        // Asked before anything is built, so a form over a model no store knows pays one lookup, and gains no
        // validator to await.
        if (RaskValidation.HasStoreRulesFor(typeof(TModel)) && !ctx.HasAsyncValidator(typeof(StoreRuleValidator)))
        {
            ctx.AddValidator(new StoreRuleValidator(ctx, typeof(TModel), LiveRenderContext.CurrentSync?.Services));
        }

        // A model with rules of its own (IRules) has them asked as a field is committed and on submit.
        if (!ctx.HasAsyncValidator(typeof(RulesFieldValidator)) && RulesFieldValidator.Applies(ctx.Model))
        {
            ctx.AddValidator(new RulesFieldValidator());
        }
    }

    // Which form, when a page has several. Nothing identifies a Form intrinsically, so this leans on
    // whatever the author already wrote — an id, a name, a class — and says nothing when there is none,
    // rather than inventing a label that would not help anyone find it.
    private string Describe() => this switch
    {
        { Id: { Length: > 0 } id } => $" '#{id}'",
        { Name: { Length: > 0 } name } => $" '{name}'",
        { Class: { Length: > 0 } cls } => $" '.{cls}'",
        _ => string.Empty,
    };

    private Func<FormData, Task> BuildSubmitBridge(EditContext ctx) =>
        async formData =>
        {
            // In flight from here until the handler returns. Both edges repaint, so children built from
            // the flag can disable a button and say "Saving…" for exactly as long as the await lasts.
            // StateHasChanged rather than a props change: the flag is the form's own state, and nothing
            // above it passed it down. A synchronous handler completes before a frame exists, so this
            // pair is only observable for the async ones — which is exactly when it is wanted.
            var carried = BeginSubmit();

            // The submit a batch announced has arrived: from here every rule is asked afresh, the store's too.
            ctx.SubmitFollows = false;

            // Cleared as the next submit starts, not as it ends: a form showing "something went wrong"
            // beside a spinner for the retry would be reporting the attempt before the one running.
            _submitError = null;
            StateHasChanged();
            try
            {
                // On the handler's own context (contributing/code-analysis.md): OnSubmit never runs beside the page's repaints.
                var isValid = await Validated(ctx);
                if (isValid)
                {
                    ctx.LetGo();
                }

                await RunSubmitHandler(isValid, ctx, formData);

                // Only here: a refused submit and a handler that threw both leave the form unsaved.
                if (isValid)
                {
                    Accept(carried);
                    _over?.Close();
                }
            }
#pragma warning disable CA1031 // Any failure of the app's own save is the page's to render, not the framework's to choose between.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Called off — the reader said no to a question of the handler's (Ui.Confirm.Require), or the
                // component went away — is no failure: the form stays as typed, unsaved, with nothing said.
                if (ex is not OperationCanceledException && !Refused(ex, ctx))
                {
                    Failed(ex, ctx);
                }
            }
            finally
            {
                // Cleared however the handler left — a throwing handler must not strand the form
                // showing a submit that is no longer running.
                _submitting = false;
                StateHasChanged();
            }
        };

    // Held for the children to render — `f.Error` — instead of leaving the handler to fault: a save that fails is an
    // ordinary thing for a form to show. A page that draws nothing for it is still told, once, and the dev overlay and the
    // log have it as they have any fault.
    private void Failed(Exception ex, EditContext ctx)
    {
        _submitError = ex;
        ReportSubmitFault(ex);
        SaveFault.Tell(ctx, ex);
    }

    // Every rule asked, every field touched so its message shows. A refusal is counted before the handler runs,
    // so what OnInvalidSubmit draws already knows of it (Ui.FormTabs opens the first tab holding a message).
    private static async Task<bool> Validated(EditContext ctx)
    {
        await ctx.Validate().ConfigureAwait(false);
        ctx.TouchAllRegisteredFields();
        if (!ctx.HasValidationMessages())
        {
            return true;
        }

        ctx.NoteRefused();
        return false;
    }

    // The submit handler's [Authorize] turned the person away — nothing was saved, and a toast says why — or the
    // app's own code refused it (Shows).
    private bool Refused(Exception ex, EditContext ctx)
    {
        if (Authorization.HandlerForbiddenException.Find(ex) is not null || Refusal.Of<NotAdmitted>(ex) is not null)
        {
            ForbiddenAction.Say();
            return true;
        }

        // Refused over what the page showed, with fields this page loaded by hand: the toast says it and offers the reload.
        if (ChangedMeanwhile.Say(this, ex))
        {
            ctx.NoteRefused();
            return true;
        }

        return Refusal.Find(ex) is { } refusal && Shows(refusal, ctx);
    }

    // A refusal — the database refusing a duplicate, a rule saying no — is read where it can be answered:
    // under the fields it names, in the form's own messages, and what neither shows in a toast. No fault,
    // no f.Error. The submit stays a failure only when some sentence of it has nowhere at all to be read.
    private bool Shows(IReadOnlyList<FieldFailure> refusal, EditContext ctx)
    {
        ctx.NoteRefused();
        var unread = FieldFailurePlacement.Place(ctx, refusal);
        if (unread.Count > 0 && !Refusal.Say(unread))
        {
            return false;
        }

        RaskDiagnostics.Report(
            RaskLogLevel.Information,
            "Rask.Forms",
            $"A form submit on {GetType().Name} was refused: {Refusal.Sources(refusal)}");
        return true;
    }

    private ValueTask RunSubmitHandler(bool isValid, EditContext ctx, FormData formData)
    {
        // Typed, so the model goes straight to the handler — the non-generic Form had to DynamicInvoke
        // here, because all it held was a Delegate. With no model-shaped handler the raw FormData one
        // runs, which is what a form that only wants the posted values uses.
        var onModel = isValid ? OnSubmit : OnInvalidSubmit;
        if (onModel.HasValue || OnAnySubmit.HasValue)
        {
            _begunSubmits++;
        }

        return onModel.HasValue ? onModel.Invoke((TModel)ctx.Model) : OnAnySubmit.Invoke(formData);
    }

    // `.Attributes(("method", "get"))`, or a dialog's.
    private bool SaysItsMethod => ExtraAttrsInternal?.Keys.Any(static name => string.Equals(name, "method", StringComparison.OrdinalIgnoreCase)) == true;

    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        Delegate? submit;
        EditContext? ctx = null;
        var validated = Model is not null || Context is not null;
        if (validated)
        {
            ctx = ResolveContext();
            submit = new SubmitBridge(this, BuildSubmitBridge(ctx)).Run;
            ctx.SubmitHandler = submit;
        }
        else
        {
            submit = OnAnySubmit.Handler is { } posted ? ArgumentIgnoringHandler<FormData>.Fed(posted) : null;
        }

        if (submit is not null && LiveRenderContext.CurrentSync is { } liveCtx)
        {
            if (!SaysItsMethod)
            {
                // Nobody takes it until the page's runtime is there, nor ever where that doesn't come. The browser sends it by itself then, and its GET
                // would write all that was typed, a password too, into the address, the history and the server's log.
                AppendAttr(sb, "method", "post");
            }

            AppendAttr(sb, "data-rask-on-submit", liveCtx.RegisterHandler(submit));
            if (!validated || OnAnySubmit.HasValue)
            {
                // A handler that takes what was posted runs whatever the rules said, and a form with no
                // model has none: nothing of the page's stands between a field the browser calls invalid
                // and that handler, so the browser's own refusal of the submit is left standing (rask-input.ts).
                AppendAttr(sb, "data-rask-unvalidated", null);
            }

            // How many submits the form has refused: a submit whose answer moves it was refused, and the runtime
            // takes the reader to the first invalid field (rask-first-invalid.ts). Rides the render the submit
            // already causes, as data-rask-saved does.
            if (ctx is { Refusals: > 0 and var refusals })
            {
                AppendAttr(sb, "data-rask-refused", refusals);
            }
        }

        if (AsksToLeave)
        {
            AppendAttr(sb, "data-rask-confirm-leave", ConfirmLeave ?? BuilderRuntime.LeaveQuestion);
            if (_acceptedSubmits > 0)
            {
                // An attribute rather than a message of its own: it rides the render the submit already
                // causes, the morph applies it like any other, and it is still there for a browser that
                // reads it later. The value only has to differ from the one before.
                AppendAttr(sb, "data-rask-saved", _acceptedSubmits);
            }

            if (_readerEdits != _savedReaderEdits || _chosen.Exists(static c => c.Differs))
            {
                AppendAttr(sb, "data-rask-edited", null);
            }
        }
    }

    Type IPostedForm.Over => typeof(TModel);

    System.Reflection.MethodInfo? IPostedForm.Takes => AppHandler.MethodOf(OnSubmit.HasValue ? OnSubmit.Handler : OnAnySubmit.Handler);

    int IPostedForm.Begun => _begunSubmits;

    int IPostedForm.Taken => _acceptedSubmits;

    // In flight from here. Answers how many of the reader's picks the submit found as it began: those are
    // saved with it (Accept), and one made while its handler was still awaiting is not.
    private int BeginSubmit()
    {
        _submitting = true;
        return _readerEdits;
    }

    private void Accept(int carried)
    {
        _acceptedSubmits++;
        _savedReaderEdits = carried;
        _chosen.Clear();
    }

    // Drawn again only for the first change since the form was last clean: the mark is there after it.
    void IGuardedForm.NoteReaderEdit()
    {
        if (!AsksToLeave)
        {
            return;
        }

        var wasClean = _readerEdits == _savedReaderEdits;
        _readerEdits++;
        if (wasClean)
        {
            StateHasChanged();
        }
    }

    void IGuardedForm.NoteReaderEdit(object target, string member, object? before, object? after)
    {
        if (!AsksToLeave)
        {
            return;
        }

        var wasChanged = _readerEdits != _savedReaderEdits || _chosen.Exists(static c => c.Differs);
        var chosen = _chosen.Find(c => ReferenceEquals(c.Target, target) && string.Equals(c.Member, member, StringComparison.Ordinal));
        if (chosen is null)
        {
            chosen = new ChosenMember(target, member, before);
            _chosen.Add(chosen);
        }

        chosen.Now = after;
        var isChanged = _readerEdits != _savedReaderEdits || _chosen.Exists(static c => c.Differs);
        if (wasChanged != isChanged)
        {
            StateHasChanged();
        }
    }

    private sealed class ChosenMember(object target, string member, object? opened)
    {
        private readonly object? _opened = opened;

        internal object Target => target;

        internal string Member => member;

        internal object? Now { get; set; } = opened;

        internal bool Differs => !SameValue(_opened, Now);

        private static bool SameValue(object? a, object? b) =>
            Equals(a, b)
            || (a is System.Collections.IEnumerable x && b is System.Collections.IEnumerable y && a is not string && b is not string
                && x.Cast<object?>().SequenceEqual(y.Cast<object?>()));
    }

    /// <summary>
    ///     Tells the tooling about a submit the form caught, so holding it on <c>f.Error</c> costs neither
    ///     the development error overlay nor the log entry. An error boundary is deliberately NOT tripped:
    ///     the page asked for this failure by rendering <c>f.Error</c>, and replacing it with the
    ///     boundary's fallback would take away the very thing it wrote.
    /// </summary>
    private void ReportSubmitFault(Exception ex)
    {
        RaskDevToolsHook.Active?.ComponentFaulted(this, ex, ErrorSource.Action, caught: true);
        RaskDiagnostics.Report(
            RaskLogLevel.Error,
            "Rask.Forms",
            $"A form submit on {GetType().Name} failed",
            ex);
    }
}
