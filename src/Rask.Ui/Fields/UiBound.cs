namespace Rask;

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

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>: a name where no field around it gives one.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    string IFieldControl.ControlId => ControlId;

    private protected string ControlId => FieldId.Derive(this, Id, Bind, null);

    LambdaExpression? IFieldControl.Bound => Bind;

    bool IFieldControl.Locked => IsOff;

    bool IFieldControl.Beside => Beside;

    private protected virtual bool Beside => false;

    Component IFieldControl.Over<TOther>(Expression<Func<TOther>> bind) => this;

    /// <summary>Whether nobody may change it here: disabled at the call site, not this reader's to change, or a member that is only shown, <c>[Editable(false)]</c>.</summary>
    private protected bool IsLocked => IsOff || (Bind is not null && IsKept(ExpressionAccessor.Parse(Bind)));

    /// <summary>Whether it is drawn disabled whatever it is: at the call site, or while the stored value of its field is ticked to go.</summary>
    private protected bool IsOff => Disabled == true || (Bind is not null && StoredValue.IsCleared(ExpressionAccessor.Parse(Bind)));

    private static bool IsKept(ExpressionAccessor.Accessor bound) => RaskValidation.IsReadOnly(bound) || RaskValidation.ShapeOf(bound) is { ReadOnly: true };

    /// <summary>Whether anything asks what the reader chooses. Where nothing does, the browser keeps it and a form reads it there: the page is sent nothing.</summary>
    private protected bool IsHeard => Bind is not null || OnChange.HasValue || AfterBind.HasValue;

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

    /// <summary>The control with what the call site says of it, over what it says by itself: as on any plain element.</summary>
    private protected TControl Said<TControl>(TControl control)
        where TControl : Element
    {
        control = Kit.Given(control, Attributes);
        if (Aria is not null)
        {
            control = control.Aria(Pairs.With(Aria, [.. (control.Aria ?? Pairs.None).Select(static name => (name.Key, name.Value))]));
        }

        return Data is null ? control : control.Data(Pairs.With(Data, [.. (control.Data ?? Pairs.None).Select(static mark => (mark.Key, mark.Value))]));
    }

    // The form it was drawn in: a press is heard outside any walk, where nobody says which form that was.
    private EditContext? _form;

    /// <summary>Says under the field why what the reader gave was not taken; the member keeps what it held.</summary>
    private protected void Refuse(string said)
    {
        if (Bind is { } bind)
        {
            _form?.NoteUnread(ExpressionAccessor.Parse(bind).Field, said);
        }
    }

    private protected T? Current()
    {
        var (_, form, current) = FormCommit.Resolve(this);
        _form = form ?? _form;
        return current;
    }

    private protected Task Commit(T value)
    {
        var (accessor, resolved, current) = FormCommit.Resolve(this);
        var form = resolved ?? _form;
        return Answers.IsNoChange(accessor, form, current, value, several: false)
            ? Task.CompletedTask
            : FormCommit.CommitAsync(this, accessor, form, value);
    }
}
