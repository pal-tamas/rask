namespace Rask;

/// <summary>shadcn's <c>SidebarGroupAction</c>: a small button at the end of a group's heading. One with an icon alone needs a name: <c>.Aria("label", …)</c>.</summary>
public sealed partial class UiSidebarGroupAction : UiSidebarPress
{
    private protected override string PressSlot => "sidebar-group-action";

    private protected override string Part => "group-action";

    private protected override string? Look => UiLook.SidebarGroupAction;
}
