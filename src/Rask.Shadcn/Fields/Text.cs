namespace Rask.Shadcn;

/// <summary>What a control of its own, bound to nothing, takes of an element.</summary>
public abstract partial class UiPlain : Component, IFieldControl
{
    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>What it is posted under, in a form of the browser's own.</summary>
    public string? Name { get; set; }

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    bool IFieldControl.Beside => Beside;

    private protected virtual bool Beside => false;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Over(bind);

    private protected abstract Component Over<T>(Expression<Func<T>> bind);
}

/// <summary>shadcn's <c>Input</c>. <c>Ui.Input.Bind(() =&gt; order.Name)</c> two-way binds it; inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiInput : UiTextInput
{
    private protected override Component Over<T>(Expression<Func<T>> bind) => Same(Ui.Input.Bind(bind));
}

/// <summary>shadcn's <c>InputGroupInput</c>: the input of a group, which draws the frame for it. It binds as <see cref="UiInput" /> does.</summary>
public sealed partial class UiInputGroupInput : UiTextInput
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => Look.Input + " " + Look.InputGroupInput;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Same(Ui.InputGroupInput.Bind(bind));
}

/// <summary>What the kit's inputs share.</summary>
public abstract partial class UiTextInput : UiPlain
{
    private protected virtual string Slot => "input";

    private protected virtual string Drawn => Look.Input;

    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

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

    /// <summary>The same steps on the one over the field's member.</summary>
    private protected Component Same<T>(UiBoundTextInput<T> over)
    {
        (over.Id, over.Class, over.Placeholder, over.Disabled, over.ReadOnly, over.Autofocus) = (Id, Class, Placeholder, Disabled, ReadOnly, Autofocus);
        (over.MaxLength, over.Autocomplete, over.Type, over.Live, over.Blur) = (MaxLength, Autocomplete, Type, Live, Blur);
        BuilderRuntime.MarkChanged(over);
        return over;
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<string>().Id(Id).Name(Name).Class(Drawn, Class).Data(Pairs.With(Data, ("slot", Slot))).Aria(Aria).Type(Type).Placeholder(Placeholder).Autocomplete(Autocomplete)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Autofocus(Autofocus == true).Attributes(Pairs.Of(Pairs.When(Required == true, "required", null)));
}

/// <summary>shadcn's <c>Textarea</c>, bound or plain as <see cref="UiInput" /> is.</summary>
public sealed partial class UiTextarea : UiTextBox
{
    private protected override Component Over<T>(Expression<Func<T>> bind) => Same(Ui.Textarea.Bind(bind));
}

/// <summary>shadcn's <c>InputGroupTextarea</c>: the textarea of a group, which draws the frame for it. It binds as <see cref="UiTextarea" /> does.</summary>
public sealed partial class UiInputGroupTextarea : UiTextBox
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => Look.Textarea + " " + Look.InputGroupTextarea;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Same(Ui.InputGroupTextarea.Bind(bind));
}

/// <summary>What the kit's textareas share.</summary>
public abstract partial class UiTextBox : UiPlain
{
    private protected virtual string Slot => "textarea";

    private protected virtual string Drawn => Look.Textarea;

    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>How many lines it shows.</summary>
    public int? Rows { get; set; }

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

    /// <summary>The same steps on the one over the field's member.</summary>
    private protected Component Same<T>(UiBoundTextBox<T> over)
    {
        (over.Id, over.Class, over.Placeholder, over.Rows, over.Disabled, over.ReadOnly) = (Id, Class, Placeholder, Rows, Disabled, ReadOnly);
        (over.Autofocus, over.MaxLength, over.Live, over.Blur) = (Autofocus, MaxLength, Live, Blur);
        BuilderRuntime.MarkChanged(over);
        return over;
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Textarea.Of<string>().Id(Id).Name(Name).Class(Drawn, Class).Data(Pairs.With(Data, ("slot", Slot))).Aria(Aria).Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true);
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
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>;

/// <summary>shadcn's <c>InputGroupInput</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupInput")]
public sealed partial class UiBoundInputGroupInput<T> : UiBoundTextInput<T>
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => Look.Input + " " + Look.InputGroupInput;
}

/// <summary>What the kit's bound inputs share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextInput<T> : UiBound<T>
{
    private protected virtual string Slot => "input";

    private protected virtual string Drawn => Look.Input;

    /// <inheritdoc cref="UiTextInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiTextInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiTextInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiTextInput.Autocomplete" />
    public string? Autocomplete { get; set; }

    /// <inheritdoc cref="UiTextInput.Type" />
    public InputType? Type { get; set; }

    /// <inheritdoc cref="UiTextInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiTextInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Input.Value(Value).OnChange(OnChange);
        return input.Id(ControlId).Class(Drawn, Class).Data("slot", Slot).Type(Type).Placeholder(Placeholder ?? DisplayNames.PromptOf(Bind)).Autofocus(Autofocus == true)
            .MaxLength(MaxLength).Autocomplete(Autocomplete).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}

/// <summary>shadcn's <c>Textarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiTextarea")]
public sealed partial class UiBoundTextarea<T> : UiBoundTextBox<T>;

/// <summary>shadcn's <c>InputGroupTextarea</c> over a member.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiInputGroupTextarea")]
public sealed partial class UiBoundInputGroupTextarea<T> : UiBoundTextBox<T>
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => Look.Textarea + " " + Look.InputGroupTextarea;
}

/// <summary>What the kit's bound textareas share.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTextBox<T> : UiBound<T>
{
    private protected virtual string Slot => "textarea";

    private protected virtual string Drawn => Look.Textarea;

    /// <inheritdoc cref="UiTextInput.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTextBox.Rows" />
    public int? Rows { get; set; }

    /// <inheritdoc cref="UiTextInput.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiTextInput.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiTextInput.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiTextInput.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiTextInput.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var area = Bind is { } bind ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur) : Textarea.Value(Value).OnChange(OnChange);
        return area.Id(ControlId).Class(Drawn, Class).Data("slot", Slot).Placeholder(Placeholder).Rows(Rows)
            .MaxLength(MaxLength).Disabled(Disabled == true).ReadOnly(ReadOnly == true).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}
