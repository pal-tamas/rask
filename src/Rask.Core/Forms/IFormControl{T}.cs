using System.Linq.Expressions;

namespace Rask.Core.Forms;

// The contract a custom form control implements so the generator can give it a chain with two
// mutually exclusive openings — bound (`Control.Bind(() => model.Field)`, two-way binding + per-field
// validation) and controlled (`Control.Value(v).OnChange(…)`, or `Control.Of<T>()`, parent-owned
// state). A control declares the value type T once; the generator reads it off the interface and
// emits the typed surface.
//
// Members use fixed names (Bind/Validate/…/Value/OnChange/…) — the generator recognizes them by
// name. The openings (`Bind`, `Value`) live only on the chain's entry, so taking one leaves the other
// unreachable; the steps that FOLLOW an opening are ordinary setters on the control and are not gated
// by mode (a Validate on a controlled control compiles and is never read). By mode:
//   bound      — Value, Checked, OnChange, OnInput are never read (the model owns the value)
//   controlled — Bind, Validate, AfterBind are never read (no expression is parsed)
// Checked and OnInput are not interface members (only Input and Textarea declare them), but
// they are recognized by the same name rule wherever they appear on an IFormControl<T>: bound mode
// derives the checkbox state from the model and installs its own oninput write-back, so a control
// reads neither.
// `Validate<T>` and the async `Func<T, ValueTask<IEnumerable<string>>>` are the two shapes a rule can take; a control
// declares ONE `Validator<T>` property that accepts either, and the generated step has an overload per
// shape. OnChange and AfterBind are `Callback<T>` for the same reason, and OnChange is auto-wrapped
// (AutoCallback) so invoking it re-renders the consumer.
//
// The kit's controls (Rask.Ui: Ui.Select/Ui.CheckboxGroup/Ui.RadioGroup) are the worked
// examples. In Render, hand the rule to the EditContext through the carrier — `RegisterValidator` below
// passes `Validate?.Rule` to `ctx.RegisterFieldValidator` together with the accessor's getter.
/// <summary>
///     What a form control implements to be bound: <c>Bind</c>, <c>Validate</c> and <c>AfterBind</c> for a value the model owns,
///     <c>Value</c> and <c>OnChange</c> for one its parent owns. The build gives such a control a chain with both openings and
///     nothing else to write.
/// </summary>
/// <remarks>
///     <para>
///         <c>Input</c>, <c>Select</c> and <c>Textarea</c> are built on it, and so is every bound control of the kit. A control of
///         your own gets the same two-way binding, per-field rules and controlled mode when it declares the five members and
///         calls the helpers below. This is for a control that draws itself from several elements; one that wraps a single
///         <c>&lt;input&gt;</c> forwards <c>Bind</c> to Core's <c>Input</c> and does nothing else.
///     </para>
///     <para><b>The shape</b></para>
///     <para>
///         A control is a <c>sealed partial</c> generic <c>Component</c> over its value type, declaring five properties of fixed
///         names. <c>Validator&lt;T&gt;</c> takes a rule written synchronously or with <c>async</c>, and <c>Callback&lt;T&gt;</c>
///         an <c>Action&lt;T&gt;</c> or a <c>Func&lt;T, Task&gt;</c>: one property for each, no pair of them and no <c>…Async</c>
///         twin. They are structs, not delegates, so that <c>.Validate(rule)</c> on the chain reaches the step and not the
///         property. Read them through <c>Invoke</c>, or the helpers.
///     </para>
///     <list type="table">
///         <listheader><term>Opening the chain with</term><description>Mode</description></listheader>
///         <item><term><c>MyControl.Bind(() =&gt; model.Field)</c></term>
///             <description>bound: <c>Validate</c> and <c>AfterBind</c> apply; a second <c>Validate</c> adds a rule</description></item>
///         <item><term><c>MyControl.Value(v).OnChange(…)</c>, <c>MyControl.Of&lt;T&gt;()</c></term>
///             <description>controlled: the parent owns the value</description></item>
///     </list>
///     <para>
///         The two openings are on the entry only, so once one is taken the other is not there. The steps after it are not
///         gated: <c>Validate</c> on a controlled control compiles and is never read. <c>Of&lt;T&gt;()</c> is there for every
///         generic control, for the one that has no value yet. A control over a value type has a plain <c>Value</c>, and also
///         takes <c>Bind</c> over the nullable: <c>bool?</c> binds a <c>bool</c> control. The getter returns
///         <c>null</c> while it is unset, so read it with <c>accessor.Getter() is bool b &amp;&amp; b</c>, never with a cast.
///     </para>
///     <para><b>What a Render does</b></para>
///     <list type="number">
///         <item><description>Bound: <c>ExpressionAccessor.Parse(Bind)</c>, then <c>Binding.ResolveBindingContext(accessor.Target)</c>
///             for the form's <see cref="EditContext" />, which is <c>null</c> outside a form.</description></item>
///         <item><description>Bound: <c>RegisterValidator(accessor, context)</c> on every render. Handing it the rule each
///             time also drops the rule of a consumer that stopped giving one.</description></item>
///         <item><description>Draw the value from <c>accessor.Getter()</c> when bound, from <c>Value</c> when controlled.</description></item>
///         <item><description>On a change, bound: <c>accessor.Setter(value)</c>, <c>Binding.NotifyAndValidateField(context,
///             accessor.Field)</c> and <c>InvokeAfterBind(value)</c>. Controlled: <c>InvokeOnChange(value)</c>.</description></item>
///         <item><description>Bound: draw <c>Validation.Message.Template(…).For(Bind)</c> where the messages should be.</description></item>
///     </list>
///     <para>
///         The helpers are called through the interface, <c>((IFormControl&lt;T&gt;)this).RegisterValidator(…)</c>.
///         <c>ControlledChangeHandler()</c> is a DOM change handler for a control that wraps a native element: it parses the
///         text to <c>T</c> and calls <c>OnChange</c>.
///         Beside them <c>Binding</c> has <c>FormatValue</c> and <c>TryParseValue</c> for the text of a value and back, and
///         <c>SetCollectionMembership</c> for a control bound to an <c>ICollection&lt;T&gt;</c>.
///         <c>RaskValidation.IsRequired(Bind)</c> says whether the bound field must be filled, from its type: write
///         <c>aria-required</c> from it, on a role that has the state, and never work it out yourself.
///     </para>
///     <para><b>When it writes</b></para>
///     <para>
///         A control that commits from a handler of its own writes as it is chosen, as the example does. One that wraps a Core
///         <c>Input</c> takes the timing of the wrapped input: pass <c>Bind</c>, <c>Validate</c> and <c>Live</c>,
///         <c>Blur</c> and <c>Debounce</c> on, and the control writes when a bound input would.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Calling <c>RegisterValidator</c> once, or not at all, and using <c>new MyControl()</c>. Register on every render, and
///         build the control through its chain: the chain is what sets <c>Bind</c> and the rule.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.Linq.Expressions;
///
/// public sealed partial class SegmentedControl<TValue> : Component, IFormControl<TValue>
/// {
///     public required IEnumerable<TValue> Options { get; set; }
///
///     public TValue? Value { get; set; }
///     public Callback<TValue> OnChange { get; set; }
///
///     public Expression<Func<TValue>>? Bind { get; set; }
///     public Validator<TValue>? Validate { get; set; }
///     public Callback<TValue> AfterBind { get; set; }
///
///     protected override Component? Render()
///     {
///         var self = (IFormControl<TValue>)this;
///         ExpressionAccessor.Accessor? accessor = null;
///         EditContext? context = null;
///         var current = Value;
///         if (Bind is not null)
///         {
///             accessor = ExpressionAccessor.Parse(Bind);
///             context = Binding.ResolveBindingContext(accessor.Target);
///             self.RegisterValidator(accessor, context);
///             current = accessor.Getter() is TValue held ? held : default;
///         }
///
///         var children = new List<Component?>(Options.Select(option =>
///             Button.Key(option).Type(ButtonType.Button)
///                 .Class(EqualityComparer<TValue>.Default.Equals(option, current) ? "active" : "")
///                 .OnClick(() => Pick(accessor, context, option))[option?.ToString() ?? ""]));
///         if (Bind is not null)
///         {
///             children.Add(Validation.Message.Template(errors => Div[errors[0]]).For(Bind));
///         }
///
///         return Div[children];
///     }
///
///     private async Task Pick(ExpressionAccessor.Accessor? accessor, EditContext? context, TValue value)
///     {
///         var self = (IFormControl<TValue>)this;
///         if (accessor is null)
///         {
///             await self.InvokeOnChange(value);
///             return;
///         }
///
///         accessor.Setter(value);
///         await Binding.NotifyAndValidateField(context, accessor.Field);
///         await self.InvokeAfterBind(value);
///     }
/// }
///     ]]></code>
/// </example>
/// <example>
///     <para>Bound, with a rule, and controlled:</para>
///     <code><![CDATA[
/// public sealed partial class PlanPage : Component
/// {
///     private static readonly string[] Plans = ["Free", "Pro", "Team"];
///     private readonly Subscription _subscription = new();
///     private string _picked = "Free";
///
///     protected override Component? Render() => [
///         Form.Model(_subscription).OnSubmit(_ => { })[
///             SegmentedControl.Bind(() => _subscription.Plan).Options(Plans)
///                 .Validate(plan => plan == "" ? ["Pick a plan."] : []),
///             Button.Type(ButtonType.Submit)["Subscribe"]
///         ],
///         SegmentedControl.Value(_picked).Options(Plans).OnChange(plan => _picked = plan),
///         P[_picked]
///     ];
///
///     private sealed class Subscription
///     {
///         public string Plan { get; set; } = "";
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="form-controls" title="Building form controls" group="Forms" order="6" steps="none"
///       description="Write a control of your own that binds to a model property, takes rules and works controlled too, by implementing IFormControl."
///       search="Custom form controls in C#: IFormControl bind" />
public interface IFormControl<T> : IFormControl
{
    // Bound mode — two-way binds an lvalue of type T and drives the ambient EditContext.
    //
    // Carriers, not delegates: the chain's receiver is the control itself, and a delegate-typed property
    // there would be invocable — `control.Validate(rule)` would bind to it and fail (CS1593) instead of
    // reaching the same-named setter. `Validator<T>` and `Callback<T>` are structs, so lookup falls through.
    /// <summary>
    ///     Two-way binds this control to a model property: <c>.Bind(() =&gt; _model.Email)</c>. Pass the
    ///     property itself, as a lambda — the expression is what lets the control read the current value,
    ///     write the new one back, and name the field to the surrounding <c>Form</c>'s validation.
    ///     <para>
    ///         Binding is one of the two ways to open a control, and it excludes the other: a bound control
    ///         cannot also be given a <see cref="Value" />, because that would be two sources of truth for
    ///         the same field. Choose <see cref="Bind" /> when the model owns the value and
    ///         <see cref="Value" /> when the parent does.
    ///     </para>
    /// </summary>
    Expression<Func<T>>? Bind { get; set; }

    LambdaExpression? IFormControl.Bound => Bind;

    /// <summary>
    ///     A validation rule for this field, run when its value arrives — with the next action, unless the
    ///     control says <c>.Live()</c> or <c>.Blur()</c> — and on submit. Return the messages that reject the
    ///     value, or an empty sequence to accept it.
    ///     <para>
    ///         Takes either shape: a synchronous rule, or an asynchronous one that has to await something —
    ///         checking a username against the server, say. There is no second property to choose between,
    ///         so there is no pair to set both halves of and no rule about which wins.
    ///     </para>
    ///     <para>
    ///         This is per-field validation, next to the field it guards. Rules that span several fields
    ///         (password confirmation, a date range) belong on the model — through the <c>Form</c>'s
    ///         validator — since no single field owns them.
    ///     </para>
    ///     <para>
    ///         An asynchronous rule runs each time the value arrives, and the latest value wins: at each
    ///         pause in typing for a <c>.Live()</c> field, on leaving a <c>.Blur()</c> one, with the next
    ///         action otherwise. A check too expensive even for that
    ///         belongs in the form's own rule, which runs once, on submit. Let the value
    ///         through rather than blocking the form if the check itself fails. Client-side validation is a
    ///         convenience, never a control: always validate again on the server.
    ///     </para>
    ///     <para>
    ///         A second <c>.Validate(…)</c> on the chain adds a rule: they run in the order written, and a
    ///         rule is not asked about a value an earlier one rejected.
    ///     </para>
    /// </summary>
    Validator<T>? Validate { get; set; }

    /// <summary>
    ///     Runs just after a bound write succeeded, with the value that was written. Use it for the work
    ///     that follows a change — recalculating a total, filtering a dependent list — rather than for
    ///     setting the value itself, which the bind already did.
    ///     <para>
    ///         Bound mode only. In controlled mode the parent already knows, through
    ///         <see cref="OnChange" />.
    ///     </para>
    /// </summary>
    Callback<T> AfterBind { get; set; }

    // Controlled mode — the parent owns Value and is notified of changes.

    /// <summary>
    ///     The control's value, supplied by the parent. This is controlled mode: the value shown is exactly
    ///     what you pass, so the control does not change on its own — handle <see cref="OnChange" />, store
    ///     the new value, and pass it back, or the field appears frozen to the user.
    ///     <para>
    ///         Mutually exclusive with <see cref="Bind" />, which is the simpler choice whenever a model
    ///         property can own the value.
    ///     </para>
    /// </summary>
    T? Value { get; set; }

    /// <summary>
    ///     Called with the new value when the user changes this control, in controlled mode. Store it and
    ///     pass it back through <see cref="Value" /> — the re-render is automatic, so no
    ///     <c>StateHasChanged</c> call is needed.
    /// </summary>
    Callback<T> OnChange { get; set; }

    // The single delegate the EditContext dispatches — sync or async, whichever the consumer set. The
    // carrier already holds exactly one, so there is nothing left to collapse here; the member stays
    // because the registration below and every control's Render read the rule through one name.
    Delegate? Validator => Validate?.Rule;

    // Registers the per-field validator for the bound field (no-op when context is null). Passing the
    // collapsed Validator each render also clears a stale rule when the consumer drops it, so call it every
    // render. Replaces the boilerplate `ctx?.RegisterFieldValidator(acc.Field, …, () => acc.Getter())` line.
    void RegisterValidator(ExpressionAccessor.Accessor accessor, EditContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.RegisterFieldValidator(
            accessor.Field,
            RequiredValue.Of(
                DraftRule.Of<T>(ValueBinding.Rule<T>(RaskValidation.RuleFor<T>(accessor.Field, Validator, accessor.UnderOptional), accessor), accessor, context),
                accessor),
            () => accessor.Getter());
        // Record the binding's authoring component so a two-way write re-renders it (and any derived UI it
        // owns outside the control/Form) automatically — no StateHasChanged on the consumer surface. Prefer
        // the bind expression's root component (`() => _model.Field`); when the bind closed over a loop
        // local (`() => item.Field`, root is a closure, not a component) fall back to the control's creating
        // parent — the component whose Render() authored this control, which is exactly where the derived UI
        // lives. Without the fallback a wrapper control (Ui.Checkbox/Ui.Input/…) would re-render only itself and a
        // sibling deriving from the same model property would go stale.
        context.TrackBindingOwner(accessor.Field,
            accessor.Owner as Component ?? BindingConsumerRegistry.Resolve(this));
    }

    // Runs the post-bind hook with the freshly-bound value. `Invoke` hands back a completed ValueTask for a
    // synchronous hook and `AsTask()` makes that the cached completed task, so the sync path never
    // acquires a Task it did not need.
    Task InvokeAfterBind(T value) => AfterBind.Invoke(value).AsTask();

    // Notifies the controlled-mode consumer of a new value, in whichever shape they wrote it.
    Task InvokeOnChange(T value) => OnChange.Invoke(value).AsTask();

    // Bridges a DOM string change to the typed OnChange — parse the raw value to T (identity
    // for string; enums / IParsable<T> round-trip via Binding.TryParseValue), then notify. Shared by
    // every control's controlled mode; returns null when no controlled change handler is wired. Call it
    // through the interface (`((IFormControl<T>)this).ControlledChangeHandler()`) and register the result as
    // the element's `data-rask-on-change` handler.
    Delegate? ControlledChangeHandler()
    {
        if (!OnChange.HasValue)
        {
            return null;
        }

        BoundFieldHandlers.RefuseUnreadable(typeof(T), "A control with an OnChange");

        // Re-render the component that OWNS the callback (the consumer), not this control. The
        // control is Element-derived (Select/Input/Textarea), so the generator skips AutoCallback
        // wrapping (the !isElement hot-path guard), and the registered handler's Target is this
        // control — so RegisterHandler's owner heuristic would dirty-mark the control, never the
        // consumer whose state OnChange mutates. Resolve the consumer and notify it after the typed
        // callbacks run.
        //
        // DelegateOwner.Resolve, not a bare `Target as Component`: a handler that captures a local
        // ALONGSIDE `this` — `OnChange: v => Rename(i, v)` inside a loop, or a data grid's per-row
        // checkbox — is lowered to a compiler display class, so `Target as Component` is null and the
        // consumer silently never re-renders. Resolve unwraps the closure's captured `this` (and nested
        // closures) to find the defining component, which is the same rule RegisterHandler and
        // AutoCallback already apply. It also refuses to resolve to an Element, so it cannot regress to
        // dirty-marking the control itself.
        var consumer = DelegateOwner.Resolve(OnChange.Handler);

        return new Func<string, Task>(async raw =>
        {
            if (Binding.TryParseValue(typeof(T), raw, out var parsed) && parsed is T value)
            {
                await InvokeOnChange(value).ConfigureAwait(false);
                consumer?.StateHasChanged();
            }
        });
    }
}
