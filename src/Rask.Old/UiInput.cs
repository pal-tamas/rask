using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
/// Flux UI's input: <c>Ui.Input.Bind(() =&gt; m.Email).Label("Email")</c>.
/// </summary>
/// <remarks>
/// <para>
/// A form control. <c>.Bind(() =&gt; model.Age)</c> two-way binds — <typeparamref name="T" /> is the member's
/// type, so the value is parsed and written back for you — and drives the surrounding form's validation;
/// <c>.Value(x)</c> with <c>OnChange</c> leaves the value with the parent; <c>.Of&lt;string&gt;()</c> opens one
/// with no value yet. The binding itself is <c>Rask.Core</c>'s <c>Input&lt;T&gt;</c>, which this draws.
/// </para>
/// <para>
/// <c>Label</c>, <c>Description</c> and <c>DescriptionTrailing</c> wrap it in a
/// <see cref="UiField" /> with its <see cref="UiError" />, as Flux's shorthand does. Without them it is the
/// input alone, to be placed in a <c>Ui.Field</c> or a <c>Ui.InputGroup</c> of your own.
/// </para>
/// <para>
/// The root is a wrapper <c>div</c> (<c>data-ui-input</c>) holding the <c>&lt;input&gt;</c>
/// (<c>data-ui-control</c>) and whatever sits inside the box: <c>Class</c> goes to the wrapper,
/// <c>InputClass</c> to the input.
/// </para>
/// </remarks>
public sealed partial class UiInput<T> : Component, IFormControl<T>, IUiFormControl, IUiPressable
{
    /// <inheritdoc cref="IUiFormControl.Label" />
    public string? Label { get; set; }

    /// <inheritdoc cref="IUiFormControl.Description" />
    public string? Description { get; set; }

    /// <inheritdoc cref="IUiFormControl.DescriptionTrailing" />
    public string? DescriptionTrailing { get; set; }

    /// <summary>Shown while the input is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>How tall it is. 40px unless this says smaller.</summary>
    public Ui.InputSize? Size { get; set; }

    /// <summary>Outlined, or filled for a value that is shown rather than asked for.</summary>
    public Ui.InputVariant? Variant { get; set; }

    /// <summary>Takes no input and is skipped by the keyboard.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Shows its value and takes focus, but cannot be edited.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>
    ///     Draws the error state. A bound input is invalid on its own while its form holds a message for it.
    /// </summary>
    public bool? Invalid { get; set; }

    /// <summary>A file input takes several files.</summary>
    public bool? Multiple { get; set; }

    /// <summary>
    ///     The pattern the text is held to — <c>9</c> a digit, <c>a</c> a letter, <c>*</c> either, anything else as
    ///     written: <c>"(999) 999-9999"</c>. For an input over a <c>string</c>.
    /// </summary>
    /// <remarks>
    ///     The runtime holds each keystroke to it (<c>data-rask-mask</c>), and the value drawn and the value
    ///     committed are laid into it here, so a value that arrives unshaped is shown shaped.
    /// </remarks>
    public string? Mask { get; set; }

    /// <summary>A Heroicon inside the box, before what is typed — or content of your own there.</summary>
    public UiInputIcon? Icon { get; set; }

    /// <summary>A Heroicon inside the box, after what is typed — or content of your own, a button usually.</summary>
    public UiInputIcon? IconTrailing { get; set; }

    /// <summary>A shortcut shown at the end of the box — <c>"⌘K"</c>. A hint: the page binds the key.</summary>
    public string? Kbd { get; set; }

    /// <summary>A button at the end of the box that empties it, shown while there is something to clear.</summary>
    public bool? Clearable { get; set; }

    /// <summary>A button at the end of the box that copies what it holds, and shows a tick for two seconds.</summary>
    public bool? Copyable { get; set; }

    /// <summary>A button at the end of a password input that shows what was typed, and hides it again.</summary>
    public bool? Viewable { get; set; }

    /// <summary>Renders a <c>&lt;button&gt;</c> drawn as the input, showing <see cref="Placeholder" />.</summary>
    public Ui.InputAs? As { get; set; }

    /// <summary>Classes for the <c>&lt;input&gt;</c> itself, where <see cref="Class" /> reaches the wrapper.</summary>
    public string? InputClass { get; set; }

    /// <summary>
    ///     Attributes for the <c>&lt;input&gt;</c> itself (the button, drawn <see cref="Ui.InputAs.Button" />), written as given — what Flux forwards to it:
    ///     <c>.Attributes(("aria-label", "Search keys"))</c>, <c>("required", "")</c>, <c>("autocomplete", "email")</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>Classes for the wrapper <c>div</c>: widths and margins.</summary>
    public string? Class { get; set; }

    /// <inheritdoc cref="Element.Id" />
    public string? Id { get; set; }

    /// <inheritdoc cref="IUiFormControl.ShowValidation" />
    public bool? ShowValidation { get; set; }

    /// <inheritdoc cref="IUiFormControl.AriaRequired" />
    public Fn<bool>? AriaRequired { get; set; }

    /// <summary>Which input this is — email, password, date, file. Derived from <typeparamref name="T" /> when unset.</summary>
    public InputType? Type { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Value" />
    public T? Value { get; set; }

    /// <inheritdoc cref="IFormControl{T}.OnChange" />
    public Callback<T> OnChange { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Bind" />
    public Expression<Func<T>>? Bind { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Validate" />
    public Validator<T>? Validate { get; set; }

    /// <inheritdoc cref="IFormControl{T}.AfterBind" />
    public Callback<T> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as the reader types, after a 150 ms pause, and validates then:
    ///     <c>Ui.Input.Bind(() =&gt; m.Title).Live()</c>. Flux's <c>wire:model.live</c>. Without it a bound
    ///     field says nothing until the next action, and its value travels with that — Flux's <c>wire:model</c>.
    /// </summary>
    public bool? Live
    {
        get => _timing.Live;
        set => _timing.Live = value;
    }

    /// <summary>
    ///     Binds when the reader leaves the field, and validates then:
    ///     <c>Ui.Input.Bind(() =&gt; m.Name).Blur()</c>. Flux's <c>wire:model.blur</c>.
    /// </summary>
    public bool? Blur
    {
        get => _timing.Blur;
        set => _timing.Blur = value;
    }

    /// <summary>
    ///     Binds as the reader types, once typing has paused for this long, and validates then:
    ///     <c>Ui.Input.Bind(() =&gt; m.Name).Debounce(300.Milliseconds)</c>. Flux's
    ///     <c>wire:model.live.debounce.300ms</c>.
    /// </summary>
    public TimeSpan? Debounce
    {
        get => _timing.Debounce;
        set => _timing.Debounce = value;
    }

    /// <summary>
    ///     Waits for the next action even in a form over an operation, which otherwise has the field commit as it is
    ///     left: <c>Ui.Input.Bind(() =&gt; m.Name).Defer()</c>. Livewire's <c>wire:model.defer</c>. A <c>.Live()</c>,
    ///     <c>.Blur()</c> or <c>.Debounce(…)</c> beside it wins.
    /// </summary>
    public bool? Defer
    {
        get => _timing.Defer;
        set => _timing.Defer = value;
    }

    private BindTiming _timing;

    /// <summary>Runs on every keystroke with the raw text, which is often not yet a valid <typeparamref name="T" />.</summary>
    public Callback<string> OnInput { get; set; }

    /// <summary>Runs when files are chosen in a file input.</summary>
    public Callback<IReadOnlyList<IRaskFile>> OnFiles { get; set; }

    /// <summary>Runs when the input rendered <see cref="Ui.InputAs.Button" /> is pressed.</summary>
    public Callback OnClick { get; set; }

    /// <summary>The lowest accepted value of a number or a date, as the attribute: <c>"0"</c>, <c>"2026-01-01"</c>.</summary>
    public string? Min { get; set; }

    /// <summary>The highest accepted value, as the attribute.</summary>
    public string? Max { get; set; }

    /// <summary>The granularity the value snaps to — <c>"0.01"</c>, <c>"any"</c>.</summary>
    public string? Step { get; set; }

    /// <summary>The most characters that can be typed. The browser refuses the rest and says nothing.</summary>
    public int? MaxLength { get; set; }

    /// <summary>
    ///     The fewest characters it takes: the browser refuses a shorter value on submit. A bound field whose value object
    ///     declares <c>MinLength</c> is given it without this.
    /// </summary>
    public int? MinLength { get; set; }

    /// <summary>Takes focus when the page arrives. One per page.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>A handle to the <c>&lt;input&gt;</c>, for code that focuses or measures it.</summary>
    public ElementRef? Ref { get; set; }

    /// <summary>The name the value posts under from a plain HTML form. The bound member's name unless set.</summary>
    public string? Name { get; set; }

    // The id of an input nothing names — no Id, no bound member, no label. Its own, so that a label written
    // beside it, its clear button and its copy button reach THIS input and not the first such one on the page.
    private string? _ownId;

    // Flux's `mask:dynamic="$money($input)"`, when the chain says `.Money()`.
    private MoneyMarks? _money;

    // The badge a bound field gives its input (Ui.Field.Bind(…).Badge(…)): Flux's input takes none of its own.
    private string? _badge;

    /// <summary>
    ///     Shows an amount grouped as it is typed — Flux's <c>mask:dynamic="$money($input)"</c>:
    ///     <c>Ui.Input.Bind(() =&gt; m.Amount).Money()</c> shows <c>1234.56</c> as <c>1,234.56</c>, and
    ///     <c>.Money(decimals: ",", thousands: " ")</c> as <c>1 234,56</c>.
    /// </summary>
    /// <remarks>
    ///     A bound number receives the amount read with these marks, whatever the reader's language says a comma
    ///     is: <c>"1 234,56"</c> is <c>1234.56</c>. The input is a text field, as Flux's is.
    /// </remarks>
    /// <param name="decimals">The decimal mark, one character.</param>
    /// <param name="thousands">The mark between groups of three digits, one character.</param>
    /// <param name="precision">How many decimals can be typed; 0 for whole amounts.</param>
    /// <returns>This input.</returns>
    public UiInput<T> Money(string decimals = ".", string thousands = ",", int precision = 2) =>
        Money(UiMoney.Marks(decimals, thousands, precision));

    /// <summary>Shows an amount grouped as it is typed, with marks already checked. The kit's own chain step, for <c>Ui.Autocomplete</c>.</summary>
    /// <param name="marks">The marks, or null for a plain field.</param>
    internal UiInput<T> Money(MoneyMarks? marks)
    {
        _money = marks;
        // What a generated step does when it writes a new value: the input is drawn again with it.
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <summary>The badge beside the label, from the bound field this input is drawn by. The kit's own chain step.</summary>
    /// <param name="badge">The field's badge, or null for the automatic one.</param>
    internal UiInput<T> Badged(string? badge)
    {
        _badge = badge;
        // What a generated step does when it writes a new value: the input is drawn again with it.
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <summary>The control this input is the text box of, when it is one's: its list and its bound member.</summary>
    internal UiInputHost? Host { get; private set; }

    /// <summary>Makes this input the text box of a control that drops a list under it. The kit's own chain step.</summary>
    /// <param name="host">What that control adds to the input.</param>
    internal UiInput<T> HostedBy(UiInputHost host)
    {
        Host = host;
        // What a generated step does when it writes a new value: the input is drawn again with it.
        BuilderRuntime.MarkChanged(this);

        return this;
    }

    /// <inheritdoc />
    string IUiFieldControl.ControlId => Id is null && (Host?.Bound ?? Bind) is null && Label is null
        ? _ownId ??= UiFieldId.Own(UiInstanceCounter.Next())
        : UiFieldId.Derive(this, Id, Host?.Bound ?? Bind, Label);

    string? IUiFormControl.Badge => _badge;

    LambdaExpression? IUiFieldControl.Bound => Host?.Bound ?? Bind;

    private bool IsFile => Type == InputType.File;

    // Whether the stored value is to be cleared on save (UiStoredClear): the box is drawn disabled meanwhile.
    private bool _cleared;

    private bool ShowsClear => Clearable == true && Disabled != true && ReadOnly != true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var field = UiWithField.For(this);
        if (As == Ui.InputAs.Button)
        {
            return field.Wrap(AsButton(field));
        }

        if (IsMoney)
        {
            return field.Wrap(MoneyBox(field));
        }

        return field.Wrap(IsFile ? FileShell(field) : Box(field));
    }

    // Flux always draws the wrapper, icons or not: it is what `Class` and an input group reach.
    private Component Box(UiWithField field)
    {
        // A stored value the field never holds, which a × takes away on save (an operation's nullable secret or file).
        var clear = Host is null && Disabled != true && ReadOnly != true ? UiStoredClear.Of(Bind, field.ControlId) : null;
        _cleared = clear?.IsCleared == true;
        var leading = Icon is { } icon ? Div.Class(UiInputLook.Leading)[Glyph(icon)] : null;
        var trailing = Trailing(field.ControlId, clear is { IsCleared: false } ? clear.Clear() : null);

        // What a list hangs from, when the input is the text box of a control that drops one.
        var anchor = Host is { } host ? "anchor-name:--" + host.AnchorName : null;

        Component box = Div.Class(UiInputLook.Root, Class).Data("ui-input", "").Style(anchor)[
            leading,
            Control(field, leading is not null, trailing is not null),
            trailing
        ];

        // A field with a × always sits in the wrapper, so clicking it only comes or goes with the note: the box keeps its place.
        if (clear is null)
        {
            return box;
        }

        var note = clear.IsCleared ? clear.Cleared() : null;
        return Div[box, note];
    }

    private HTMLInputElement<T> Control(UiWithField field, bool leading, bool trailing)
    {
        // Bind and Value are the two openings of Core's input, and both hand back the same element.
        var input = Bind is { } bind
            ? Input.Bind(bind).Validate(Validate).AfterBind(Committed).Live(Live).Blur(Blur).Debounce(Debounce).Defer(Defer)
            : Input.Value(Masked(Value)).OnChange(Writable(Changed));

        if (Host is not null)
        {
            input = input.Role("combobox").Autocomplete("off");
        }

        if (Mask is { } mask)
        {
            input = input.Data("rask-mask", mask);
        }

        if (_money is { } money)
        {
            input.Money = money;
            input = input.Data("rask-mask-money", money.Attribute);
        }

        return input
            .Id(field.ControlId)
            .Name(Name)
            .Ref(Ref)
            .OnInput(Writable(OnInput))
            .Type(Type ?? (_money is null ? null : InputType.Text))
            .Placeholder(Placeholder ?? (ShowsClear ? " " : null))
            .Min(Min)
            .Max(Max)
            .Step(Step)
            .MaxLength(MaxLength)
            .MinLength(MinLength)
            .Autofocus(Autofocus == true)
            .Disabled(Disabled == true || _cleared)
            .ReadOnly(ReadOnly == true)
            .Aria(Host?.AriaOver(field.Aria) ?? field.Aria)
            .Attributes(Marks(field.Invalid))
            .Class(
                UiInputLook.Control,
                UiInputLook.Size(Size ?? Ui.InputSize.Base),
                UiInputLook.Padding(leading, trailing),
                UiInputLook.Variant(Variant ?? Ui.InputVariant.Outline),
                KeptCase,
                InputClass);
    }

    // The case the bound field is kept in, so the input draws its text in it: capitals or small letters.
    private string? KeptCase => Bind is { } bind ? UiInputLook.Case(RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))) : null;

    private IReadOnlyDictionary<string, string?> Marks(bool invalid)
    {
        var marks = UiInputLook.Marks(invalid, Attributes);

        return Host?.MarksOver(marks) ?? marks;
    }

    private static Component Glyph(UiInputIcon icon) =>
        icon.Content ?? Ui.Icon.Name(icon.Name!.Value).Mini;

    // The parent's callbacks as they are, unless a mask has to see the value first.
    private Callback<T> Committed => Mask is null ? AfterBind : new Callback<T>(MaskedAfterBind);

    // Read-only, the browser lets nobody change the field, so its change and input handlers are not wired: a frame
    // that sends one was written by hand. Core does the same for a bound field (DrawnReadOnly); this is the unbound one.
    private Callback<TValue> Writable<TValue>(Callback<TValue> handler) => ReadOnly == true ? default : handler;

    private Callback<T> Changed => Mask is null ? OnChange : new Callback<T>(MaskedOnChange);

    private T? Masked(T? value) => Mask is { } mask && value is string text ? (T)(object)UiInputMask.Format(mask, text) : value;

    private async Task MaskedOnChange(T value) => await OnChange.Invoke(Masked(value)!).ConfigureAwait(false);

    // Core writes what was typed and validates it; a masked input then lays it into the pattern and validates that.
    private async Task MaskedAfterBind(T value)
    {
        var masked = Masked(value)!;
        if (Bind is { } bind && !EqualityComparer<T>.Default.Equals(masked, value))
        {
            var accessor = ExpressionAccessor.Parse(bind);
            accessor.Setter(masked);
            await Binding
                .NotifyAndValidateField(Binding.ResolveBindingContext(accessor.Target), accessor.Field)
                .ConfigureAwait(false);
        }

        await AfterBind.Invoke(masked).ConfigureAwait(false);
    }
}
