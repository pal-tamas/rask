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
        return box.Id(ControlId).Type(InputType.Checkbox).Class(look, Class).Data(("slot", slot), ("size", "default")).Disabled(IsLocked).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy);
    }
}

/// <summary>shadcn's <c>Checkbox</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiCheckbox")]
public sealed partial class UiBoundCheckbox<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("checkbox", Look.Checkbox).Role("checkbox"); // said though it is one: shadcn's classes read it
}

/// <summary>shadcn's <c>Switch</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiSwitch")]
public sealed partial class UiBoundSwitch<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("switch", Look.Switch).Role("switch");
}

/// <summary>shadcn's <c>Checkbox</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiCheckbox : UiPlain
{
    /// <summary>Ticked at first.</summary>
    public bool? Checked { get; set; }

    private protected override bool Beside => true;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Checkbox.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<bool>().Type(InputType.Checkbox).Role("checkbox").Id(Id).Name(Name).Class(Look.Checkbox, Class).Data(Pairs.With(Data, ("slot", "checkbox"))).Aria(Aria).Checked(Checked).Disabled(Disabled == true);
}

/// <summary>shadcn's <c>Switch</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiSwitch : UiPlain
{
    /// <summary>On at first.</summary>
    public bool? Checked { get; set; }

    /// <summary>How large it is.</summary>
    public Ui.SwitchSize? Size { get; set; }

    private protected override bool Beside => true;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Switch.Bind(bind).Id(Id).Class(Class).Disabled(Disabled);

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Of<bool>().Type(InputType.Checkbox).Role("switch").Id(Id).Name(Name).Class(Look.Switch, Class).Aria(Aria).Checked(Checked).Disabled(Disabled == true)
            .Data(Pairs.With(Data, ("slot", "switch"), ("size", Size == Ui.SwitchSize.Sm ? "sm" : "default")));
}
