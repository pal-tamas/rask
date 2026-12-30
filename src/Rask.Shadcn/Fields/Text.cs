namespace Rask.Shadcn;

/// <summary>What the text controls take, bound or not.</summary>
internal interface ITextSteps
{
    string? Placeholder { get; set; }
    bool? Disabled { get; set; }
    bool? ReadOnly { get; set; }
    bool? Autofocus { get; set; }
    int? MaxLength { get; set; }
    int? Rows { get; set; }
    string? Autocomplete { get; set; }
    InputType? Type { get; set; }
    bool? Live { get; set; }
    bool? Blur { get; set; }
}

/// <summary>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiInput : UiPart, IFieldControl, ITextSteps
{
    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>What it holds at first.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether it is shown and can't be changed.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>Whether the browser asks for it before it submits.</summary>
    public bool? Required { get; set; }

    /// <summary>Whether it takes the focus as it arrives.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>The most characters it takes.</summary>
    public int? MaxLength { get; set; }

    /// <summary>What the browser may fill it with.</summary>
    public string? Autocomplete { get; set; }

    /// <summary>What it is for: an e-mail address, a password, a file.</summary>
    public InputType? Type { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    int? ITextSteps.Rows { get; set; }

    /// <inheritdoc />
    protected override string? TagName => "input";

    private protected override string Slot => "input";

    private protected override string? Look => Shadcn.Look.Input;

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Input.Bind(bind).Taking(this, Id, Class);

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        foreach (var (name, value) in new[] { ("type", Type?.ToHtml()), ("placeholder", Placeholder), ("value", Value), ("autocomplete", Autocomplete), ("maxlength", MaxLength?.ToString(CultureInfo.InvariantCulture)) })
        {
            if (value is not null)
            {
                AppendAttr(sb, name, value);
            }
        }

        foreach (var (name, on) in new[] { ("disabled", Disabled), ("readonly", ReadOnly), ("required", Required), ("autofocus", Autofocus) })
        {
            if (on == true)
            {
                AppendAttr(sb, name, null);
            }
        }
    }
}

/// <summary>shadcn's <c>Textarea</c>, bound or plain as <see cref="UiInput" /> is.</summary>
public sealed partial class UiTextarea : UiPart, IFieldControl, ITextSteps
{
    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>How many lines it shows.</summary>
    public int? Rows { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether it is shown and can't be changed.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>Whether it takes the focus as it arrives.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>The most characters it takes.</summary>
    public int? MaxLength { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    string? ITextSteps.Autocomplete { get; set; }

    InputType? ITextSteps.Type { get; set; }

    /// <inheritdoc />
    protected override string? TagName => "textarea";

    private protected override string Slot => "textarea";

    private protected override string? Look => Shadcn.Look.Textarea;

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Textarea.Bind(bind).Taking(this, Id, Class);

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        foreach (var (name, value) in new[] { ("placeholder", Placeholder), ("rows", Rows?.ToString(CultureInfo.InvariantCulture)), ("maxlength", MaxLength?.ToString(CultureInfo.InvariantCulture)), ("disabled", Disabled == true ? "" : null), ("readonly", ReadOnly == true ? "" : null) })
        {
            if (value is not null)
            {
                AppendAttr(sb, name, value);
            }
        }
    }
}

/// <summary>What every bound control of the kit has: the member, its rule, its id, and what the field around it says.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBound<T> : Component, IFieldControl, IFormControl<T>
{
    /// <summary>The member it reads and writes.</summary>
    public Expression<Func<T>>? Bind { get; set; }

    /// <summary>A rule for the member, run when its value arrives.</summary>
    public Validator<T>? Validate { get; set; }

    /// <summary>Runs after the member was written.</summary>
    public Callback<T> AfterBind { get; set; }

    /// <summary>What it holds, where the page keeps it.</summary>
    public T? Value { get; set; }

    /// <summary>Runs with the new value, where the page keeps it.</summary>
    public Callback<T> OnChange { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Its id; from the member's name when unset.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    string IFieldControl.ControlId => ControlId;

    private protected string ControlId => UiFieldId.Derive(this, Id, Bind, null);

    LambdaExpression? IFieldControl.Bound => Bind;

    bool IFieldControl.Locked => Disabled == true;

    bool IFieldControl.Beside => Beside;

    private protected virtual bool Beside => false;

    Component IFieldControl.Over<TOther>(Expression<Func<TOther>> bind) => this;

    /// <summary>Whether nobody may change it here: disabled at the call site, or not this reader's to change.</summary>
    private protected bool IsLocked => Disabled == true || (Bind is not null && RaskValidation.IsReadOnly(ExpressionAccessor.Parse(Bind)));

    /// <summary>The names assistive tech reads for a control that is not one of the browser's own.</summary>
    private protected Dictionary<string, string?> Names()
    {
        var names = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (FieldScope.For(ControlId) is { } scope)
        {
            names["labelledby"] = scope.ControlId + "-label";
            names["describedby"] = scope.DescribedBy;
            names["invalid"] = scope.Invalid ? "true" : null;
            names["required"] = scope.Required ? "true" : null;
        }

        return names.Where(static n => n.Value is not null).ToDictionary(StringComparer.Ordinal);
    }

    private protected T? Current() => UiFormCommit.Resolve(this).Current;

    private protected Task Commit(T value)
    {
        var (accessor, context, _) = UiFormCommit.Resolve(this);
        return UiFormCommit.CommitAsync(this, accessor, context, value);
    }
}

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBound<T>, ITextSteps
{
    /// <inheritdoc cref="UiInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiInput.Autocomplete" />
    public string? Autocomplete { get; set; }

    /// <inheritdoc cref="UiInput.Type" />
    public InputType? Type { get; set; }

    /// <inheritdoc cref="UiInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiInput.Blur" />
    public bool? Blur { get; set; }

    int? ITextSteps.Rows { get; set; }

    internal UiBoundInput<T> Taking(ITextSteps from, string? id, string? classes)
    {
        TextSteps.Copy(from, this);
        (Id, Class) = (id, classes);
        Rask.Core.Live.BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Input.Value(Value).OnChange(OnChange);
        return input.Id(ControlId).Class(Look.Input, Class).Data("slot", "input").Type(Type).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind)).Autofocus(Autofocus == true)
            .MaxLength(MaxLength).Autocomplete(Autocomplete).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}

/// <summary>shadcn's <c>Textarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiTextarea")]
public sealed partial class UiBoundTextarea<T> : UiBound<T>, ITextSteps
{
    /// <inheritdoc cref="UiInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextarea.Rows" />
    public int? Rows { get; set; }

    /// <inheritdoc cref="UiInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiInput.Blur" />
    public bool? Blur { get; set; }

    string? ITextSteps.Autocomplete { get; set; }

    InputType? ITextSteps.Type { get; set; }

    internal UiBoundTextarea<T> Taking(ITextSteps from, string? id, string? classes)
    {
        TextSteps.Copy(from, this);
        (Id, Class) = (id, classes);
        Rask.Core.Live.BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var area = Bind is { } bind ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Textarea.Value(Value).OnChange(OnChange);
        return area.Id(ControlId).Class(Look.Textarea, Class).Data("slot", "textarea").Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}

internal static class TextSteps
{
    internal static void Copy(ITextSteps from, ITextSteps to) =>
        (to.Placeholder, to.Disabled, to.ReadOnly, to.Autofocus, to.MaxLength, to.Rows, to.Autocomplete, to.Type, to.Live, to.Blur) =
        (from.Placeholder, from.Disabled, from.ReadOnly, from.Autofocus, from.MaxLength, from.Rows, from.Autocomplete, from.Type, from.Live, from.Blur);
}
