namespace Rask.Shadcn;

/// <summary>What a checkbox and a switch share: a hidden box the browser ticks, with the look over it.</summary>
/// <remarks>The browser's own <c>&lt;input type=checkbox&gt;</c>, so the keyboard, the label and the form are the platform's.</remarks>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
public abstract partial class UiToggled<T> : UiBound<T>
{
    /// <summary>Ticked at first, where nothing is bound.</summary>
    public bool? Checked { get; set; }

    private protected override bool Beside => true;

    private protected HTMLInputElement<T> Box(string slot, string look)
    {
        var box = Bind is { } bind ? Input.Bind(bind).Validate(Validate).AfterBind(AfterBind) : Input.Value(Value).OnChange(OnChange).Checked(Checked);
        return box.Id(ControlId).Type(InputType.Checkbox).Class(look, Class).Data("slot", slot).Disabled(IsLocked).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}

/// <summary>shadcn's <c>Checkbox</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiCheckbox")]
public sealed partial class UiBoundCheckbox<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("checkbox", Look.Checkbox);
}

/// <summary>shadcn's <c>Switch</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiSwitch")]
public sealed partial class UiBoundSwitch<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("switch", Look.Switch).Role("switch").Data("size", "default");
}

/// <summary>shadcn's <c>Checkbox</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiCheckbox : UiPart, IFieldControl
{
    /// <summary>Ticked at first.</summary>
    public bool? Checked { get; set; }

    /// <summary>Whether it can't be ticked.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override string? TagName => "input";

    private protected override string Slot => "checkbox";

    private protected override string? Look => Shadcn.Look.Checkbox;

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    bool IFieldControl.Beside => true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Checkbox.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        Plain.Box(sb, Checked, Disabled, AppendAttr);
    }
}

/// <summary>shadcn's <c>Switch</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiSwitch : UiPart, IFieldControl
{
    /// <summary>On at first.</summary>
    public bool? Checked { get; set; }

    /// <summary>Whether it can't be switched.</summary>
    public bool? Disabled { get; set; }

    /// <summary>How large it is.</summary>
    public Ui.SwitchSize? Size { get; set; }

    /// <inheritdoc />
    protected override string? TagName => "input";

    private protected override string Slot => "switch";

    private protected override string? PartRole => "switch";

    private protected override string? Look => Shadcn.Look.Switch;

    private protected override (string Name, string Value)? Mark => ("size", Size == Ui.SwitchSize.Sm ? "sm" : "default");

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    bool IFieldControl.Beside => true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Switch.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        Plain.Box(sb, Checked, Disabled, AppendAttr);
    }
}

internal static class Plain
{
    internal static void Box(StringBuilder sb, bool? on, bool? disabled, Action<StringBuilder, string, string?> append)
    {
        append(sb, "type", "checkbox");
        if (on == true)
        {
            append(sb, "checked", null);
        }

        if (disabled == true)
        {
            append(sb, "disabled", null);
        }
    }
}
