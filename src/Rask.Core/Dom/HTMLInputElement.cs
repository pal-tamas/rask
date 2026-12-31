using System.Linq.Expressions;
using System.Text;
using Rask.Core.Forms;
using Rask.Core.Live;
using RaskFileType = Rask.Core.Forms.IRaskFile;

namespace Rask.Core;

// The typed layer over MDN's HTMLInputElement (generated from mdn.snapshot.json, abstract, every plain
// attribute). What MDN cannot know lives here: the bound value's type T, and what follows from it. The input
// `type`, `name`, `value`/`checked` and a fractional `step` are derived from T and the Bind expression at render
// time, so this layer owns those five attributes and writes them after the generated ones.
//
// Type derivation from T: bool→checkbox, numeric→number, DateOnly→date, DateTime(Offset)→datetime-local,
// TimeOnly/TimeSpan→time, everything else→text. A plain string input keeps "no type unless set"; bound mode
// and non-string T default the type from T. `Input.Bind(() => model.Age)` → HTMLInputElement<int>.

/// <summary>
///     An <c>&lt;input&gt;</c> typed by the value it edits: <c>Bind</c> takes an expression naming the field, and
///     Rask parses, validates and writes back the value for you. Every input needs a label.
/// </summary>
/// <remarks>
///     <para>
///         <c>Bind</c> is on <c>Select</c> and <c>Textarea</c> too, and on every control of the kit. What they do is the same.
///         When the value is written is on <see href="https://rask.sh/docs/guides/forms/">forms</see>.
///     </para>
///     <para><b>What Bind reads</b></para>
///     <list type="table">
///         <listheader><term>From the property</term><description>The input gets</description></listheader>
///         <item><term>its name</term>
///             <description><c>name</c> is the property's name; <c>.Name(…)</c> says another</description></item>
///         <item><term>its type</term><description>
///             <c>bool</c> a checkbox; a number <c>number</c>; <c>DateOnly</c> <c>date</c>; <c>DateTime</c> and <c>DateTimeOffset</c>
///             <c>datetime-local</c>; <c>TimeOnly</c> and <c>TimeSpan</c> <c>time</c>; anything else <c>text</c>. <c>.Type(…)</c>
///             says another</description></item>
///         <item><term>a fractional type</term>
///             <description><c>step="any"</c>, so <c>42.50</c> is accepted; <c>.Step("0.01")</c> says another</description></item>
///         <item><term>a value object</term><description>the value it holds, shaped by its rules: see
///             <see href="https://rask.sh/docs/guides/value-objects/">value objects</see></description></item>
///     </list>
///     <para>
///         Every <c>IParsable&lt;T&gt;</c> of .NET binds with no setup, and so does an enum, by its name. A type of
///         your own is registered once with <see cref="Rask.Core.Forms.RaskBinding.RegisterParsable{T}" /> when the app is
///         published as WebAssembly with AOT. A password, and a field whose <c>autocomplete</c> is <c>current-password</c>,
///         <c>new-password</c> or <c>one-time-code</c>, sends what was typed to the model and never gets it back: the server
///         writes nothing to it but an empty text.
///     </para>
///     <para><b>Bound or controlled</b></para>
///     <para>The step that opens the chain says where the value lives, and the other opening is then not on the chain.</para>
///     <list type="table">
///         <listheader><term>Opened with</term><description>The value lives</description></listheader>
///         <item><term><c>.Bind(() =&gt; model.Field)</c></term>
///             <description>in the model; <c>Validate</c> and <c>AfterBind</c> apply</description></item>
///         <item><term><c>.Value(v)</c> or <c>.Of&lt;T&gt;()</c></term>
///             <description>in your code; <c>OnInput</c> and <c>OnChange</c> apply</description></item>
///     </list>
///     <para>
///         A step of the other mode compiles and does nothing: a bound input writes the model itself, so its <c>OnInput</c> is
///         never called. For a side effect on each write, say <c>AfterBind</c>. A controlled input is not bound: it hears
///         every key, as <c>OnInput</c> gives it.
///     </para>
///     <para><b>What an emptied field becomes</b></para>
///     <list type="table">
///         <listheader><term>The property</term><description>Emptied, it holds</description></listheader>
///         <item><term>a nullable value type: <c>int?</c>, <c>DateOnly?</c></term><description><c>null</c></description></item>
///         <item><term><c>string?</c></term>
///             <description><c>null</c>; <c>""</c> with <c>[DisplayFormat(ConvertEmptyStringToNull = false)]</c></description></item>
///         <item><term><c>string</c></term><description><c>""</c></description></item>
///         <item><term><c>int</c>, <c>DateOnly</c> or an enum, in a form, when the field must be filled</term>
///             <description>what it held, and the field says <c>This field is required.</c></description></item>
///     </list>
///     <para>
///         Text the property cannot hold, <c>1.5</c> in an <c>int</c> or half a date, is not an empty field and never the old value:
///         the model keeps what it held, the field says <c>Enter a whole number.</c>, <c>Enter a number.</c>,
///         <c>The number is out of range.</c>, <c>Enter a valid date.</c> or <c>Enter a valid time.</c> in the reader's
///         language, and the submit does not run until a value arrives that fits. A required field says this instead of
///         "required", and a <c>.Validate(…)</c> is not asked.
///     </para>
///     <para><b>After the write</b></para>
///     <para>
///         A write marks the field changed, runs <c>AfterBind</c> (only when a value was written), marks it touched and runs
///         its rules. <c>AfterBind</c> takes a synchronous or an asynchronous handler, and an async one is awaited before the
///         page is drawn again, so a dependent list can show that it is loading with no <c>StateHasChanged</c>.
///     </para>
///     <para><b>What a choice takes</b></para>
///     <para>
///         A <c>Select</c> takes a value only when an enabled <c>&lt;option&gt;</c> of the latest render sends it. Anything else,
///         an id the reader was never shown, is refused: the model keeps its value, no rule runs, and a warning that names the
///         control is written to the <c>Rask.Forms</c> log. It is not an authorization check: the choices you draw are the ones
///         you decided this reader may pick. A control drawn disabled takes no event at all. <c>Select.Bind(…).Multiple()</c>
///         binds a <c>string[]</c>, <c>List&lt;string&gt;</c>, <c>HashSet&lt;string&gt;</c> or one of the string collection
///         interfaces, and each change replaces the whole collection; <c>OnSelect</c> hands over the picked values as a list.
///     </para>
///     <para><b>Files</b></para>
///     <para>
///         A file input does not bind. Give it <c>OnFiles</c>, which receives the chosen files, and constrain it with
///         <c>Accept</c> and <c>Multiple</c>. Check a file's name, size and type again on the server: they come from the browser.
///         Storing the bytes is on <see href="https://rask.sh/docs/guides/http-and-files/">files</see>.
///     </para>
///     <para><b>A model with parts and rows</b></para>
///     <para>
///         A nested member binds as a top-level one does, and takes its own <c>.Validate(…)</c>. A field is the object that owns
///         it plus its name, so removing a row drops what its fields said. In a loop, bind the loop's variable, which each
///         iteration has of its own. With <c>for</c>, copy the index into a local first, or every row binds the last one.
///     </para>
///     <para>
///         Validating a nested model reads its types by reflection. Whatever keeps the root model's public properties from being
///         trimmed must keep every nested type's too.
///     </para>
///     <para><b>After a redeploy</b></para>
///     <para>
///         A field the reader typed into is put back when the page reloads after a redeploy
///         (<see href="https://rask.sh/docs/guides/surviving-a-deploy/">surviving a deploy</see>), if it has an <c>id</c> or a
///         <c>name</c>; a bound input has its property's. Put <c>Data("rask-no-restore")</c> on a field, or on an element around
///         several, to keep them from being restored. A password, a file, a hidden field and a one-time code never are.
///     </para>
///     <para><b>To try</b></para>
///     <code source="NestedSubObjectDemo.cs">https://rask.sh/docs/guides/form-binding/</code>
///     <code source="NestedListForeachDemo.cs">https://rask.sh/docs/guides/form-binding/</code>
///     <code source="NestedListIndexerDemo.cs">https://rask.sh/docs/guides/form-binding/</code>
///     <code source="NestedAsyncWithLiveTotalsDemo.cs">https://rask.sh/docs/guides/form-binding/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing <c>OnInput</c> or <c>OnChange</c> on a bound input and waiting for it. It compiles and is never called: the
///         input is bound, and <c>AfterBind</c> is the step for a side effect.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Cart : Component
/// {
///     private readonly CartModel _cart = new() { Items = { new LineItem(), new LineItem() } };
///
///     protected override Component? Render() =>
///         Form.Model(_cart).OnSubmit(m => Console.WriteLine(m.Items.Count))[
///             Input.Bind(() => _cart.Customer.Street)
///                 .Validate(street => street.Length > 0 ? [] : ["Street is required."]),
///             Validation.Message.Template(errors => Div[errors[0]]).For(() => _cart.Customer.Street),
///             Input.Bind(() => _cart.Discount).Step("0.01"),
///             Table[Tbody[_cart.Items.Select(item => Tr.Key(item)[
///                 Td[Input.Bind(() => item.Description)],
///                 Td[Input.Bind(() => item.Quantity).Live()],
///                 Td[Button.Type(ButtonType.Button).OnClick(() => _cart.Items.Remove(item))["Remove"]]
///             ])]],
///             P[$"{_cart.Items.Sum(i => i.Quantity)} pieces"],
///             Button.Type(ButtonType.Submit)["Order"]
///         ];
///
///     private sealed class CartModel
///     {
///         public Address Customer { get; set; } = new();
///         public decimal Discount { get; set; }
///         public List<LineItem> Items { get; set; } = [];
///     }
///
///     private sealed class Address
///     {
///         public string Street { get; set; } = "";
///     }
///
///     private sealed class LineItem
///     {
///         public string Description { get; set; } = "";
///         public int Quantity { get; set; }
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="form-binding" title="Binding" group="Forms" order="2" steps="none"
///       description="Bind an input to a property of your model: its name, type and step come from the property, and what is typed is read back."
///       search="Two-way binding of inputs to C# properties" />
public sealed partial class HTMLInputElement<T> : HTMLInputElement, IFormControl<T>, IFormControlElement
{
    // Drawn disabled — itself or by its fieldset — it takes no event: every handler it registers is refused (#1273).
    string IFormControlElement.Control => DisabledControls.Input;

    bool IFormControlElement.DrawnDisabled => DrawnDisabled.Is(Disabled, this);

    string? IFormControlElement.PostsUnder => DrawnDisabled.PostsUnder(Name, Bind);

    // A bound control writes back and re-renders through its own handle, unlike a plain tag.
    private protected override bool OwnsRenderHandle => true;

    /// <summary>
    ///     Which control this is — text, checkbox, date, file, and so on. Choosing the right one gets you
    ///     the right mobile keyboard and the browser's own validation for free.
    /// </summary>
    public InputType? Type { get; set; }

    /// <summary>The name submitted with the form. A bound input defaults it to the bound member's name.</summary>
    public string? Name { get; set; }

    /// <summary>
    ///     The control's current value. Prefer <c>Bind</c>, which keeps it in step with your model in both
    ///     directions.
    /// </summary>
    public T? Value { get; set; }

    /// <summary>Whether a checkbox or radio starts checked.</summary>
    /// <remarks>
    ///     Controlled mode only — it is the checkbox's value. A bound control derives the checked state
    ///     from the model, so this is neither a step on a bound chain nor a parameter of the bound factory.
    /// </remarks>
    public bool? Checked { get; set; }

    /// <summary>
    ///     The granularity the value must snap to; <c>any</c> removes the restriction. A fractional bound type
    ///     defaults to <c>any</c>.
    /// </summary>
    public string? Step { get; set; }

    /// <summary>
    ///     Called on every keystroke with the raw text of the field, before any parsing — so it is the
    ///     hook for live search and character counters. Unlike <see cref="OnChange" /> it is a
    ///     <see langword="string" /> whatever <typeparamref name="T" /> is, and it fires while the value
    ///     is still half-typed and possibly not valid.
    /// </summary>
    /// <remarks>
    ///     Controlled mode only: a bound control installs its own <c>oninput</c> write-back and never
    ///     reads this. Use <see cref="AfterBind" /> for a side effect on each bound write.
    /// </remarks>
    public Callback<string> OnInput { get; set; }

    /// <summary>
    ///     Called with the parsed value once the user commits a change, in controlled mode. Store it and
    ///     pass it back through <c>Value</c>.
    /// </summary>
    public Callback<T> OnChange { get; set; }

    /// <summary>
    ///     Called with the chosen files when this is a file input. The list is empty when the user cancels
    ///     the picker, so check it before reading the first entry.
    ///     <para>
    ///         Never trust what arrives: a file's reported name, size and type all come from the client.
    ///         Re-check them on the server before storing anything.
    ///     </para>
    /// </summary>
    public Callback<IReadOnlyList<RaskFileType>> OnFiles { get; set; }

    /// <summary>
    ///     The model field this control is bound to, as an expression such as <c>() => model.Email</c>.
    ///     Rask reads the value, writes edits back, and infers the parse and the validation from the
    ///     field's type.
    /// </summary>
    public Expression<Func<T>>? Bind { get; set; }

    /// <summary>A check run on the bound value — synchronous, or asynchronous for a uniqueness lookup.</summary>
    public Validator<T>? Validate { get; set; }

    /// <summary>Runs after a successful bind, once the model has the new value.</summary>
    public Callback<T> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as the reader types, after a 150 ms pause, and validates then:
    ///     <c>Input.Bind(() =&gt; m.Title).Live()</c>. Without it a bound field says nothing until the next
    ///     action — a press on a button, a submit, Enter — and its value travels with that.
    /// </summary>
    /// <remarks>
    ///     Bound mode. On a control that is chosen rather than typed into — a checkbox, a radio, a range, a
    ///     colour — it writes the model as the choice is made, with no pause. <see cref="Debounce" /> names a
    ///     pause of your own for a field that is typed into.
    /// </remarks>
    public bool? Live
    {
        get => _timing.Live;
        set => _timing.Live = value;
    }

    /// <summary>
    ///     Binds when the reader leaves the field, and validates then:
    ///     <c>Input.Bind(() =&gt; m.Name).Blur()</c>. Nothing is sent while they type.
    /// </summary>
    /// <remarks>
    ///     Bound mode, and a field that is typed into: a checkbox, a radio, a file or a range commits as it
    ///     is chosen.
    /// </remarks>
    public bool? Blur
    {
        get => _timing.Blur;
        set => _timing.Blur = value;
    }

    /// <summary>
    ///     Binds as the reader types, once typing has paused for this long, and validates then:
    ///     <c>Input.Bind(() =&gt; m.Name).Debounce(300.Milliseconds)</c>. The pause is kept in the browser, so
    ///     the keystrokes before it cost nothing. <see cref="TimeSpan.Zero" /> sends every keystroke.
    /// </summary>
    /// <remarks>
    ///     Bound mode, and a field that is typed into: a checkbox, a radio, a file or a range commits as it
    ///     is chosen.
    /// </remarks>
    public TimeSpan? Debounce
    {
        get => _timing.Debounce;
        set => _timing.Debounce = value;
    }

    /// <summary>
    ///     Waits for the next action even in a form over an operation, which otherwise has the field commit as it is
    ///     left: <c>Input.Bind(() =&gt; m.Name).Defer()</c>. A <c>.Live()</c>,
    ///     <c>.Blur()</c> or <c>.Debounce(…)</c> beside it wins.
    /// </summary>
    public bool? Defer
    {
        get => _timing.Defer;
        set => _timing.Defer = value;
    }

    private BindTiming _timing;
    private bool _saidInvalid;
    private bool _saidRequired;
    private bool _saidMaxLength;
    private bool _saidMinLength;
    private bool _saidReadOnly;
    private bool _saidCase;
    private bool _saidAutocomplete;
    private bool _saidInputMode;
    private bool _saidPattern;
    private bool _saidMin;
    private bool _saidMax;
    private string? _shapedStep;

    // What the bound field's shape tells the input beyond its lengths: a text its autocomplete and its keyboard (a
    // value object declared from Email, Phone or Password) and its pattern where the browser reads it as .NET does
    // (HtmlPattern), a number its bounds and its step (from Number's Scale).
    // Each is the author's when set; the framework's goes again once the shape stops saying it.
    private void SayShaped(FieldShape? shape, string? resolvedType, bool takesText)
    {
        Autocomplete = SaidByShape.Text(takesText ? shape?.AutoComplete : null, Autocomplete, ref _saidAutocomplete);
        InputMode = SaidByShape.Value(takesText ? shape?.InputMode : null, InputMode, ref _saidInputMode);
        Pattern = SaidByShape.Text(takesText ? HtmlPattern.From(shape?.Pattern) : null, Pattern, ref _saidPattern);
        var numbered = resolvedType is "number" or "range" ? shape : null;
        Min = SaidByShape.Text(ShapedNumber.Min(numbered), Min, ref _saidMin);
        Max = SaidByShape.Text(ShapedNumber.Max(numbered), Max, ref _saidMax);
        _shapedStep = ShapedNumber.Step(numbered);
    }

    // A code sent to the reader has one length, which is its form. Any other text may be longer than its field takes: it stays
    // as it was typed or pasted, with the field's own message, and is not cut by the browser without a word.
    private bool IsOneTimeCode => string.Equals(Autocomplete, "one-time-code", StringComparison.Ordinal);

    // The input types the HTML spec gives maxlength and minlength to: the text-like ones (no type at all is text).
    private static bool TakesLength(string? type) =>
        type is null or "text" or "search" or "url" or "tel" or "email" or "password";

    /// <summary>
    ///     The marks of an amount this input shows grouped (<c>data-rask-mask-money</c>): its value is written with
    ///     them, and what it sends is read with them. The kit's <c>Ui.Input.Money()</c>.
    /// </summary>
    internal MoneyMarks? Money { get; set; }

    /// <summary>Over a moment, typed as text: the day of it, in the reader's form.</summary>
    internal ReaderDays? Days { get; set; }

    // The only values a bound field takes, when the kit draws what it may be sent (TakingOnly).
    private OfferedOptions? _offered;

    /// <summary>
    ///     Takes only what <paramref name="offered" /> offers, when the kit draws what the field may be sent (a tab
    ///     row's enabled tabs): anything else is refused (<see cref="OfferedGuard" />).
    /// </summary>
    internal HTMLInputElement<T> TakingOnly(OfferedOptions offered)
    {
        _offered = offered;
        return this;
    }


    protected override void WriteAttributes(StringBuilder sb)
    {
        var acc = Bind is not null ? ExpressionAccessor.Parse(Bind) : null;
        var bindCtx = acc is not null ? Binding.ResolveBindingContext(acc.Target) : null;
        if (acc is not null)
        {
            SayInvalid(bindCtx, acc.Field, ref _saidInvalid);
        }

        var resolvedType = ResolveType(acc);
        if (acc is not null && TakesAriaRequired(resolvedType))
        {
            SayRequired(acc, ref _saidRequired);
        }

        if (acc is not null)
        {
            var takesLength = TakesLength(resolvedType);
            MaxLength = SaidMaxLength(acc, MaxLength, takesLength && IsOneTimeCode, ref _saidMaxLength);
            MinLength = SaidMinLength(acc, MinLength, takesLength, ref _saidMinLength);
            ReadOnly = SaidReadOnly(acc, ReadOnly, BoundFieldHandlers.IsTypedInto(resolvedType), ref _saidReadOnly);
            Style = SaidCase(acc, takesLength, ref _saidCase);
            SayShaped(RaskValidation.ShapeOf(acc), resolvedType, takesLength);
        }

        base.WriteAttributes(sb);


        // A RADIO bound over a bool is the same control as a checkbox as far as the model is concerned:
        // it asks whether THIS option is the chosen one, and its state is `checked`. Without this it fell
        // through to the value branch and rendered `value="True"` with no checked at all. A radio bound over
        // anything else is carrying the group's value and still writes it.
        var isCheckbox = string.Equals(resolvedType, "checkbox", StringComparison.Ordinal)
                         || (string.Equals(resolvedType, "radio", StringComparison.Ordinal) && typeof(T) == typeof(bool));
        WriteValueAttributes(sb, acc, resolvedType, isCheckbox);
        MarkShapedLimits(sb);

        if (LiveRenderContext.CurrentSync is not { } ctx)
        {
            return;
        }

        if (acc is not null)
        {
            WireBound(sb, ctx, acc, bindCtx, isCheckbox, BoundFieldHandlers.IsTypedInto(resolvedType));
        }
        else
        {
            WirePlain(sb, ctx);
        }

        var files = OnFiles.Handler;
        if (files is not null)
        {
            AppendAttr(sb, "data-rask-on-files",
                ctx.RegisterHandler(ArgumentIgnoringHandler<IReadOnlyList<RaskFileType>>.Fed(files)));
        }
    }

    // A limit the framework wrote is the field's own rule, which the page checks on submit with its own sentence: the
    // runtime lets what breaks it through to the page rather than leave it to the browser's bubble (rask-input.ts). The
    // limit itself stays on the input, for its spinner, its slider and the reader's keyboard. The step is marked beside it.
    private void MarkShapedLimits(StringBuilder sb)
    {
        if (_saidPattern)
        {
            AppendAttr(sb, "data-rask-pattern", null);
        }

        if (_saidMinLength)
        {
            AppendAttr(sb, "data-rask-minlength", null);
        }

        if (_saidMin)
        {
            AppendAttr(sb, "data-rask-min", null);
        }

        if (_saidMax)
        {
            AppendAttr(sb, "data-rask-max", null);
        }
    }

    // ARIA allows aria-required on a text box, a spin button and a checkbox, and on none of these: a radio is
    // required as a group, and the rest have no empty state to refuse.
    private static bool TakesAriaRequired(string? type) =>
        type is not ("radio" or "range" or "color" or "hidden" or "button" or "submit" or "reset" or "image");

    // An explicit InputType wins, then the one the bound field's shape asks for ([EmailAddress], [DataType]) where it
    // fits T; otherwise bound mode (and non-string T) default from T, while a plain string input keeps "no type unless set".
    private string? ResolveType(ExpressionAccessor.Accessor? acc)
    {
        var resolvedType = (Type ?? (acc is null ? null : ShapedInput.For(RaskValidation.ShapeOf(acc), typeof(T))))?.ToHtml();
        if (resolvedType is null && (acc is not null || typeof(T) != typeof(string)))
        {
            resolvedType = Binding.DefaultInputType(typeof(T));
        }

        return resolvedType;
    }

    // Writes the five attributes this layer owns. Bound mode derives the value or the checked state from the
    // model, and plain or controlled mode honors the explicit Value and Checked props independently.
    private void WriteValueAttributes(StringBuilder sb, ExpressionAccessor.Accessor? acc, string? resolvedType, bool isCheckbox)
    {
        string? valueString = null;
        bool? checkedState = null;
        if (acc is null)
        {
            checkedState = Checked;
            valueString = Value is not null ? Shown(Value) : null;
        }
        else if (isCheckbox)
        {
            checkedState = acc.Getter() is true;
        }
        else
        {
            valueString = Spelling(resolvedType) is { } numbers ? numbers.Show(acc.Getter()) : ShownAs(acc.Getter(), resolvedType);
        }

        // A secret's value is the browser's: the server writes a clear and never the text (SecretField).
        var secret = SecretField.Is(resolvedType, Autocomplete, Data);
        if (secret)
        {
            valueString = SecretField.Writable(valueString);
        }

        if (resolvedType is not null)
        {
            AppendAttr(sb, "type", resolvedType);
        }

        if ((Name ?? (acc is null ? null : BoundName.Of(Bind!, acc))) is { } name)
        {
            AppendAttr(sb, "name", name);
        }

        if (valueString is not null)
        {
            AppendAttr(sb, "value", valueString);
        }

        if (secret && !SecretField.MarkedByApp(Data))
        {
            AppendAttr(sb, SecretField.Marker, null);
        }

        if (checkedState is true)
        {
            AppendAttr(sb, "checked", null);
        }

        WriteStep(sb, acc, resolvedType);
    }

    private void WriteStep(StringBuilder sb, ExpressionAccessor.Accessor? acc, string? resolvedType)
    {
        // An explicit Step always wins. Otherwise a fractional bound type needs step="any": HTML defaults
        // to step="1", so the browser's own constraint validation rejects 42.50 and never fires submit —
        // silently, with no validation message and nothing thrown. Same hazard on a range input.
        // A bound number's shape steps it first: 0.01 for a Number of two decimals, 1 for an Integer.
        var shapedStep = acc is null ? null : _shapedStep;
        var step = Step ?? (resolvedType is "number" or "range" ? shapedStep ?? BoundFieldHandlers.DefaultStep(typeof(T)) : null);
        if (step is not null)
        {
            AppendAttr(sb, "step", step);

            // The field's own rule, which the page checks with its own sentence: as a pattern of the framework's, a mismatch
            // is let through to it (rask-input.ts). A browser counts the steps from the value rendered, and after a refusal
            // that is the text refused: from 12.345 by hundredths, it calls the corrected 12.34 invalid.
            if (Step is null && shapedStep is not null)
            {
                AppendAttr(sb, "data-rask-step", null);
            }
        }
    }

    private string Shown(object? value) => ((IFieldNumbers?)Money ?? DaysIn(Type?.ToHtml()))?.Show(value) ?? Binding.FormatValue(value);

    // A moment in a date input is its day: the input shows nothing for a value with a time in it.
    private string ShownAs(object? value, string? resolvedType) =>
        value is DateTime moment && string.Equals(resolvedType, "date", StringComparison.Ordinal)
            ? Binding.FormatValue(DateOnly.FromDateTime(moment))
            : Shown(value);

    // How a bound field spells its value: an amount with its marks; a day in a text field in the reader's form; a number in a field typed into as TEXT (any
    // type but number and range — a browser sends those in the parsers' spelling) in the reader's culture, shown and
    // read alike (ReaderNumbers); anything else as it is.
    private IFieldNumbers? Spelling(string? resolvedType) =>
        (IFieldNumbers?)Money ?? (IFieldNumbers?)DaysIn(resolvedType) ?? (UnreadValue.IsNumeric(typeof(T)) && resolvedType is not ("number" or "range") && BoundFieldHandlers.IsTypedInto(resolvedType)
            ? ReaderNumbers.Instance
            : null);

    // A day in a text field is written as the reader writes one; in a date input, as the browser does.
    private ReaderDays? DaysIn(string? resolvedType) =>
        Days ?? (ReaderDays.Are(typeof(T)) && resolvedType is "text" ? ReaderDays.Alone : null);

    // Bound: a checkbox writes the model as it is ticked, a typed field when its timing says, the rest as chosen.
    private void WireBound(
        StringBuilder sb, LiveRenderContext ctx, ExpressionAccessor.Accessor acc, EditContext? bindCtx,
        bool isCheckbox, bool typedInto)
    {
        var fid = acc.Field;
        var afterBind = BoundFieldHandlers.BuildAfterBind(acc, AfterBind);
        ((IFormControl<T>)this).RegisterValidator(acc, bindCtx);

        // A field that takes only some values (the kit's tab row) takes only those, behind its guard; one drawn
        // disabled takes nothing — every handler it registers is refused (#1273) — and is written, like a choice,
        // only when it is chosen: it wires no keystroke write.
        if (_offered is not null || Disabled is true)
        {
            Func<string, Task> write = isCheckbox
                ? BoundFieldHandlers.BoolSetHandler(acc, bindCtx, fid, afterBind)
                : BoundFieldHandlers.TouchAndValidateHandler(acc, bindCtx, fid, true, afterBind);
            WriteChosenBind(sb, ctx, !_timing.WaitsForAction, _offered is { } offered ? OfferedGuard.One(write, offered) : write, bindCtx, acc);
            return;
        }

        if (isCheckbox)
        {
            WriteChosenBind(sb, ctx, !_timing.WaitsForAction, BoundFieldHandlers.BoolSetHandler(acc, bindCtx, fid, afterBind), bindCtx, acc);
            return;
        }

        // Drawn read-only, nobody can change it in the browser: it wires no write, so a forged frame has none to run.
        if (typedInto && DrawnReadOnly.Is(ReadOnly, this))
        {
            return;
        }

        if (typedInto)
        {
            var resolvedType = ResolveType(acc);
            WriteTypedBind(
                sb, ctx, _timing, acc, bindCtx, afterBind, BoundFieldHandlers.IsImmediateUpdateType(typeof(T)), Spelling(resolvedType),
                SecretField.Is(resolvedType, Autocomplete, Data));
            return;
        }

        // A radio carrying the group's value, a range, a colour: chosen, not typed. Sent as it is dragged or
        // picked only when the chain says `.Live()` and the model holds the text of it.
        if (!_timing.WaitsForAction && BoundFieldHandlers.IsImmediateUpdateType(typeof(T)))
        {
            WriteKeystrokeBind(sb, ctx, acc, bindCtx, afterBind);
            return;
        }

        WriteChosenBind(sb, ctx, !_timing.WaitsForAction,
            BoundFieldHandlers.TouchAndValidateHandler(acc, bindCtx, fid, true, afterBind), bindCtx, acc);
    }

    // An amount, or a day, reaches the parser in its spelling, read as the reader writes it; text that is none is no change.
    private Delegate? Spelled(Delegate? change)
    {
        IFieldNumbers? spelling = Money is not null && UnreadValue.IsNumeric(typeof(T)) ? Money : DaysIn(Type?.ToHtml());
        if (spelling is null || change is not Func<string, Task> parse)
        {
            return change;
        }

        return new Func<string, Task>(raw =>
        {
            var spelled = raw.Length == 0 ? raw : spelling.Read(raw);
            return spelled is null ? Task.CompletedTask : parse(spelled);
        });
    }

    // Plain / controlled.
    private void WirePlain(StringBuilder sb, LiveRenderContext ctx)
    {
        var input = OnInput.Handler;
        if (input is not null)
        {
            AppendAttr(sb, "data-rask-on-input", ctx.RegisterHandler(ArgumentIgnoringHandler<string>.Fed(input)));
        }

        var change = Spelled(((IFormControl<T>)this).ControlledChangeHandler());
        if (change is not null)
        {
            AppendAttr(sb, "data-rask-on-change", ctx.RegisterHandler(change));
        }
    }
}
