namespace Rask;

/// <summary>shadcn's <c>SidebarInput</c>: a search in a sidebar. It binds as <see cref="UiInput" /> does.</summary>
public sealed partial class UiSidebarInput : UiTextInput
{
    private protected override string Slot => "sidebar-input";

    private protected override string Drawn => UiLook.Input + " " + UiLook.SidebarInput;

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.SidebarInput.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);
}
