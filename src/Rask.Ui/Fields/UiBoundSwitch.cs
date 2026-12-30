namespace Rask;

/// <summary>shadcn's <c>Switch</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiSwitch")]
public sealed partial class UiBoundSwitch<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("switch", UiLook.Switch).Role("switch");
}
