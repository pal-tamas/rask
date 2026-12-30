namespace Rask;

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
