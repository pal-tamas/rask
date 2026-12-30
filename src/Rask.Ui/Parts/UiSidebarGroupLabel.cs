namespace Rask;

/// <summary>shadcn's <c>SidebarGroupLabel</c>: a group's heading. In a <c>Ui.CollapsibleTrigger</c> it is the button that folds the group.</summary>
public sealed partial class UiSidebarGroupLabel : UiPart, IPressable
{
    private bool _pressed;

    void IPressable.IsPressed() => _pressed = true;

    /// <inheritdoc />
    protected override string? TagName => _pressed ? "button" : "div";

    private protected override string? Slot => "sidebar-group-label";

    private protected override (string Name, string? Value)[] Marks => [("sidebar", "group-label")];

    private protected override string? Look => UiLook.SidebarGroupLabel;

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (_pressed)
        {
            AppendAttr(sb, "type", "button");
        }
    }
}
