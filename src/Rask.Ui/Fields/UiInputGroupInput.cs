namespace Rask;

/// <summary>shadcn's <c>InputGroupInput</c>: the input of a group, which draws the frame for it. It binds as <see cref="UiInput" /> does.</summary>
/// <remarks>
///     <para><b>Custom Input</b></para>
///     <para>An input of your own takes the group's frame and its focus when it says <c>.Data("slot", "input-group-control")</c>.</para>
/// </remarks>
public sealed partial class UiInputGroupInput : UiTextInput
{
    private protected override string Slot => "input-group-control";

    private protected override string Drawn => UiLook.Input + " " + UiLook.InputGroupInput;

    private protected override Component Over<T>(Expression<Func<T>> bind) =>
        Ui.InputGroupInput.Bind(bind).Id(Id).Class(Class).Placeholder(Placeholder).Disabled(Disabled).ReadOnly(ReadOnly).Autofocus(Autofocus).MaxLength(MaxLength).Autocomplete(Autocomplete).Type(Type).Live(Live).Blur(Blur);
}
