namespace Rask;

/// <summary>shadcn's <c>Checkbox</c> over a member.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiCheckbox")]
public sealed partial class UiBoundCheckbox<T> : UiToggled<T>
{
    /// <inheritdoc />
    protected override Component? Render() => UiCheckbox.Drawn(Box(), Class);
}
