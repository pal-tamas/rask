using System.Linq.Expressions;
using System.Text;
using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Core;

// The typed layer over MDN's HTMLTextAreaElement (generated, abstract, every plain attribute). The bound value
// type T is usually string; non-string T round-trips through FormatValue (T→string) and the binding parser
// (string→T). The textarea's text content is the value, emitted as a child text node by RenderChildren.

/// <summary>
///     A multi-line text field typed by the value it edits. Unlike <c>input</c>, its value is its text content,
///     and it is resizable by default — <c>Rows</c> and <c>Cols</c> only set the initial size.
/// </summary>
public sealed partial class HTMLTextAreaElement<T> : HTMLTextAreaElement, IFormControl<T>, IFormControlElement
{
    // Drawn disabled — itself or by its fieldset — it takes no event: every handler it registers is refused (#1273).
    string IFormControlElement.Control => DisabledControls.Textarea;

    bool IFormControlElement.DrawnDisabled => DrawnDisabled.Is(Disabled, this);

    string? IFormControlElement.PostsUnder => DrawnDisabled.PostsUnder(Name, Bind);

    // A bound control writes back and re-renders through its own handle, unlike a plain tag.
    private protected override bool OwnsRenderHandle => true;

    /// <summary>The name submitted with the form. A bound textarea defaults it to the bound member's name.</summary>
    public string? Name { get; set; }














    // Per-keystroke DOM handler (a textarea is inherently string-valued); not part of IFormControl, but
    // recognised as a controlled-mode member by name all the same.
    /// <summary>
    ///     Called on every keystroke with the current text — the hook for a character counter or an
    ///     autosizing textarea. It fires mid-word, so debounce anything that costs more than a render.
    /// </summary>
    /// <remarks>
    ///     Controlled mode only: a bound control installs its own <c>oninput</c> write-back and never
    ///     reads this, so it is neither a step on a bound chain nor a parameter of the bound factory. Use
    ///     <see cref="AfterBind" /> for a side effect on each bound write.
    /// </remarks>
    public Callback<string> OnInput { get; set; }


    // IFormControl<T> — bound mode.

    /// <summary>
    ///     The model field this control is bound to, as an expression such as <c>() => model.Notes</c>.
    /// </summary>
    public Expression<Func<T>>? Bind { get; set; }

    /// <summary>A check run on the bound value, synchronous or asynchronous.</summary>
    public Validator<T>? Validate { get; set; }


    /// <summary>Runs after a successful bind, once the model has the new value.</summary>
    public Callback<T> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as the reader types, after a 150 ms pause, and validates then:
    ///     <c>Textarea.Bind(() =&gt; m.Notes).Live()</c>. Without it a bound textarea says nothing until the
    ///     next action — a press on a button, a submit — and its value travels with that.
    /// </summary>
    public bool? Live
    {
        get => _timing.Live;
        set => _timing.Live = value;
    }

    /// <summary>
    ///     Binds when the reader leaves the textarea, and validates then. Nothing is sent while they type.
    /// </summary>
    public bool? Blur
    {
        get => _timing.Blur;
        set => _timing.Blur = value;
    }

    /// <summary>
    ///     Binds as the reader types, once typing has paused for this long, and validates then:
    ///     <c>Textarea.Bind(() =&gt; m.Notes).Debounce(300.Milliseconds)</c>. The pause is kept in the browser.
    ///     <see cref="TimeSpan.Zero" /> sends every keystroke.
    /// </summary>
    public TimeSpan? Debounce
    {
        get => _timing.Debounce;
        set => _timing.Debounce = value;
    }

    /// <summary>
    ///     Waits for the next action even in a form over an operation, which otherwise has the field commit as it is
    ///     left: <c>Textarea.Bind(() =&gt; m.Notes).Defer()</c>. Livewire's <c>wire:model.defer</c>. A <c>.Live()</c>,
    ///     <c>.Blur()</c> or <c>.Debounce(…)</c> beside it wins.
    /// </summary>
    public bool? Defer
    {
        get => _timing.Defer;
        set => _timing.Defer = value;
    }

    private BindTiming _timing;


    // IFormControl<T> — controlled mode.

    /// <summary>The control's current value. Prefer <c>Bind</c>.</summary>
    public T? Value { get; set; }

    /// <summary>Called with the new value when the user changes the control, in controlled mode.</summary>
    public Callback<T> OnChange { get; set; }

    // The rendered text content, resolved in WriteAttributes (bound/controlled) and emitted by
    // RenderChildren. Null leaves the plain Children content (indexer) in place.
    private string? _content;
    private bool _saidInvalid;
    private bool _saidRequired;
    private bool _saidMaxLength;
    private bool _saidMinLength;
    private bool _saidReadOnly;
    private bool _saidCase;

    // What the bound field is, said up front: invalid, required, its lengths, whether it is edited at all, in capitals.
    private void SayShape(ExpressionAccessor.Accessor acc, EditContext? bindCtx)
    {
        SayInvalid(bindCtx, acc.Field, ref _saidInvalid);
        SayRequired(acc, ref _saidRequired);
        MaxLength = SaidMaxLength(acc, MaxLength, applies: true, ref _saidMaxLength);
        MinLength = SaidMinLength(acc, MinLength, applies: true, ref _saidMinLength);
        ReadOnly = SaidReadOnly(acc, ReadOnly, applies: true, ref _saidReadOnly);
        Style = SaidCase(acc, applies: true, ref _saidCase);
    }

    // The field's own rule, which the page has a sentence for (HTMLInputElement.MarkShapedLimits).
    private void MarkShapedLimits(StringBuilder sb)
    {
        if (_saidMinLength)
        {
            AppendAttr(sb, "data-rask-minlength", null);
        }
    }

    protected override void WriteAttributes(StringBuilder sb)
    {
        // Bound mode parses the expression up front so the auto-derived `name` lands in attribute order.
        ExpressionAccessor.Accessor? acc = null;
        EditContext? bindCtx = null;
        if (Bind is not null)
        {
            acc = ExpressionAccessor.Parse(Bind);
            bindCtx = Binding.ResolveBindingContext(acc.Target);
            _content = Binding.FormatValue(acc.Getter());
            SayShape(acc, bindCtx);
        }
        else if (Value is not null)
        {
            _content = Binding.FormatValue(Value);
        }

        base.WriteAttributes(sb);

        var name = Name ?? (acc is null ? null : BoundName.Of(Bind!, acc));
        if (name is not null)
        {
            AppendAttr(sb, "name", name);
        }

        MarkShapedLimits(sb);

        if (LiveRenderContext.CurrentSync is not { } ctx)
        {
            return;
        }

        if (acc is not null)
        {
            // Bound: the model is written when the field's timing says (Component.BindTiming.cs).
            var afterBind = BoundFieldHandlers.BuildAfterBind(acc, AfterBind);
            ((IFormControl<T>)this).RegisterValidator(acc, bindCtx);
            if (Disabled is true)
            {
                // Drawn disabled, it takes nothing — every handler it registers is refused (#1273) — and wires no
                // keystroke write: it is written, like a choice, only when it is chosen.
                WriteChosenBind(
                    sb, ctx, !_timing.WaitsForAction,
                    BoundFieldHandlers.TouchAndValidateHandler(acc, bindCtx, acc.Field, true, afterBind), bindCtx, acc.Field);
                return;
            }

            // Drawn read-only, nobody can change it in the browser: it wires no write, so a forged frame has none to run.
            if (DrawnReadOnly.Is(ReadOnly, this))
            {
                return;
            }

            WriteTypedBind(
                sb, ctx, _timing, acc, bindCtx, afterBind, BoundFieldHandlers.IsImmediateUpdateType(typeof(T)),
                secret: SecretField.Is(null, Autocomplete, Data));
            return;
        }

        WirePlain(sb, ctx);
    }

    // Plain / controlled.
    private void WirePlain(StringBuilder sb, LiveRenderContext ctx)
    {
        var input = OnInput.Handler;
        if (input is not null)
        {
            AppendAttr(sb, "data-rask-on-input", ctx.RegisterHandler(ArgumentIgnoringHandler<string>.Fed(input)));
        }

        var change = ((IFormControl<T>)this).ControlledChangeHandler();
        if (change is not null)
        {
            AppendAttr(sb, "data-rask-on-change", ctx.RegisterHandler(change));
        }
    }

    protected override IEnumerable<Component?> RenderChildren() =>
        _content is not null ? [_content] : base.RenderChildren();
}
