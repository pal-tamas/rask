namespace Rask;

/// <summary>shadcn's <c>SidebarRail</c>: the sidebar's edge, which opens and closes it when it is pressed. The keyboard has the trigger.</summary>
public sealed partial class UiSidebarRail : UiSidebarPress
{
    private protected override string PressSlot => "sidebar-rail";

    private protected override string Part => "rail";

    private protected override string? Look => UiLook.SidebarRail;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        TabIndex ??= -1;
        Title ??= RaskStrings.Get(RaskString.SidebarToggle, "Toggle Sidebar");
        aria["label"] = Title;
    }
}
