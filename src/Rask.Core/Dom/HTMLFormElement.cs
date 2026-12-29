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
///         <item><term>none</term><description>with the next action</description></item>
///         <item><term><c>.Live()</c></term><description>while the reader types, 150 ms after the last key; at once for a box or a select</description></item>
///         <item><term><c>.Debounce(300.Milliseconds)</c></term><description>while the reader types, after that pause</description></item>
///         <item><term><c>.Blur()</c></term><description>as the field is left</description></item>
///     </list>
///     <para>Say <c>.Live()</c> on what the page draws while the reader is still in the form: a count, a total, a filter.</para>
///     <para><b>Rules</b></para>
///     <para>
///         A rule of one field is <c>.Validate(…)</c> on its control: the value in, the messages that refuse it out. A rule
///         over several fields is <c>.Validate(…)</c> on the form. Either may be <c>async</c>. A submit runs them all: valid
///         goes to <see cref="OnSubmit" />, invalid to <see cref="OnInvalidSubmit" />.
///     </para>
///     <para><b>While it is being saved</b></para>
///     <para>
///         A form takes one submit at a time. Until the handler has returned its submit buttons are disabled and its text
///         fields read-only, so a double click saves once. A plain button's <c>OnClick</c> is not held: a write that must
///         not run twice belongs in a form.
///     </para>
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
///     <para>The children may be a function of the submit, to draw it while it runs:</para>
///     <code source="FormSubmitStateDemo.cs">// FormSubmitStateDemo.cs, running at https://rask.sh/docs/guides/forms/</code>
/// </example>
/// <page address="forms" title="Forms" group="Frontend" order="10" search="Forms in C#: binding, validation and submit" />
public sealed partial class HTMLFormElement<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TModel>
    : HTMLFormElement, IGuardedForm
{
    // Its submitting state is its own and re-renders it (StateHasChanged), unlike a plain tag.
    private protected override bool OwnsRenderHandle => true;

    private EditContext? _context;

    private Func<FormSubmit, IEnumerable<Component?>>? _childrenFactory;
    private bool _submitting;
    private Exception? _submitError;

    // How many submits passed validation and ran their handler to the end. The browser decides that a
    // guarded form is unsaved (rask-leave.ts) and cannot know a save went through; this number changing
    // on the <form> is how it learns that it did.
    private int _acceptedSubmits;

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
    ///     Called on every submit with the raw posted fields, whether validation passed or not. The
    ///     low-level hook: prefer <see cref="OnSubmit" />, which hands you the typed model and only
    ///     runs once the form is actually valid.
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
    ///     Asks before the reader leaves the page with this form changed and not yet saved:
    ///     <c>Form.Model(m).OnSubmit(Save).ConfirmLeave("Leave without saving?")[ … ]</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The form counts as unsaved from the first thing typed or changed in it — decided in the
    ///         browser, so it asks even for a value that has not reached the server — until a submit passes
    ///         validation and its handler returns. A link inside the app, a navigation from front-end code
    ///         and the Back / Forward buttons ask with this message in the browser's own confirm dialog.
    ///         Closing the tab, reloading and a link out of the app show the browser's own leave prompt,
    ///         whose text no page can set.
    ///     </para>
    ///     <para>
    ///         A navigation the app itself makes from a handler (<c>Go.To(…)</c> after a save) never asks.
    ///     </para>
    /// </remarks>
    public string? ConfirmLeave { get; set; }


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
    ///     Gives the form children that depend on how its submit is going, ending the chain:
    ///     <c>Form.Model(m)[f =&gt; [ Button.Disabled(f.Submitting)[ … ] ]]</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This lived on a chain type of its own (<c>FormBuild&lt;T&gt;</c>) for exactly one reason: an
    ///         indexer cannot be constrained, so offering it on a form and nowhere else meant giving the
    ///         form's chain a different TYPE. The chain receives on the component now, so the indexer can
    ///         simply be declared on the only component it was ever meant for, and the third chain shape is
    ///         gone.
    ///     </para>
    ///     <para>
    ///         The factory is stored, not called: it runs on every render, inside the render walk, so a
    ///         component it builds keeps its identity — and its state — across the two renders a submit
    ///         causes. Building the children here instead would freeze them at the state the chain was
    ///         written in, which is always <see langword="false" />, and then rebuild them from scratch
    ///         every render.
    ///     </para>
    ///     <para>
    ///         It binds without ambiguity beside the three inherited fixed-list indexers because a lambda
    ///         whose parameter is untyped and whose body is a collection expression has NO natural type,
    ///         so it is not a candidate for the <c>params object?[]</c> overload that would otherwise take
    ///         anything.
    ///     </para>
    /// </remarks>
    /// <param name="children">Builds the children, given what the submit is doing — see <see cref="FormSubmit" />.</param>
    public Component this[Func<FormSubmit, IEnumerable<Component?>> children]
    {
        get
        {
            _childrenFactory = children;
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
        if (_childrenFactory is not { } factory)
        {
            return base.RenderChildren();
        }

        var built = factory(new FormSubmit(_submitting, _submitError));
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
        return ConfirmLeave is not null && LiveRenderContext.CurrentSync is { } live ? ReaderEdits.Write(live, this, bound) : bound;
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
        return onModel.HasValue ? onModel.Invoke((TModel)ctx.Model) : OnAnySubmit.Invoke(formData);
    }

    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        Delegate? submit;
        EditContext? ctx = null;
        var validated = Model is not null || Context is not null;
        if (validated)
        {
            ctx = ResolveContext();
            submit = BuildSubmitBridge(ctx);
            ctx.SubmitHandler = submit;
        }
        else
        {
            submit = OnAnySubmit.Handler is { } posted ? ArgumentIgnoringHandler<FormData>.Fed(posted) : null;
        }

        if (submit is not null && LiveRenderContext.CurrentSync is { } liveCtx)
        {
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

        if (ConfirmLeave is { } message)
        {
            AppendAttr(sb, "data-rask-confirm-leave", message);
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
        if (ConfirmLeave is null)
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
        if (ConfirmLeave is null)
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
