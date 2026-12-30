namespace Rask;

/// <summary>shadcn's <c>Switch</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiSwitch")]
public sealed partial class UiBoundSwitch<T> : UiToggled<T>
{
    /// <inheritdoc cref="UiSwitch.Size" />
    public Ui.SwitchSize? Size { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => UiSwitch.Drawn(Box(), Class, Size);
}
