namespace Rask;

/// <summary>shadcn's <c>InputGroupTextarea</c>: the textarea of a group, which draws the frame for it. It binds as <see cref="UiTextarea" /> does.</summary>
public sealed partial class UiInputGroupTextarea : UiTextBox
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => UiLook.Textarea + " " + UiLook.InputGroupTextarea;

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.InputGroupTextarea.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Rows(Rows).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Live(Live).Blur(Blur);
}
