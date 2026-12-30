namespace Rask;

/// <summary>shadcn's <c>Checkbox</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiCheckbox")]
public sealed partial class UiBoundCheckbox<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => Box("checkbox", UiLook.Checkbox).Role("checkbox"); // said though it is one: shadcn's classes read it
}
