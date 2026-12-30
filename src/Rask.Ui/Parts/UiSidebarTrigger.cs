namespace Rask;

/// <summary>shadcn's <c>SidebarTrigger</c>: the button that opens and closes the sidebar. A button written inside takes its place.</summary>
public sealed partial class UiSidebarTrigger : UiBlock
{
    /// <summary>Runs when it is pressed, beside what it does.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (Children is not null)
        {
            var own = TriggerButton.Of(Children);
            own.Data = Pairs.With(own.Data, ("sidebar", "trigger"));
            return TriggerButton.Asked(own, "sidebar-trigger", []);
        }

        var button = Ui.Button.Ghost.IconSm.Id(Id).Class(Class).Style(Style).Class(UiLook.SidebarTrigger).Data(Pairs.With(Data, ("slot", "sidebar-trigger"), ("sidebar", "trigger")))
            .Aria(Pairs.With(Aria, ("label", RaskStrings.Get(RaskString.SidebarToggle, "Toggle Sidebar"))));
        return (OnClick.HasValue ? button.OnClick(() => OnClick.Invoke().AsTask()) : button)[Lucide.PanelLeft];
    }
}
