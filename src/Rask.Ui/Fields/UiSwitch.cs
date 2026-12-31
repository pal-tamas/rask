namespace Rask;

/// <summary>shadcn's <c>Switch</c>: plain, or, inside <c>Ui.Field.Bind(…)</c>, over the field's member.</summary>
public sealed partial class UiSwitch : UiPlain
{
    /// <summary>On at first.</summary>
    public bool? Checked { get; set; }

    private protected override bool Beside => true;

    private protected override Component Over<T>(Expression<Func<T>> bind) => Ui.Switch.Bind(bind).Id(Id).Class(Class).Disabled(Disabled).Size(Size);

    /// <inheritdoc />
    protected override Component? Render() =>
        Drawn(Input.Of<bool>().Type(InputType.Checkbox).Id(Id).Name(Name).Aria(Aria).Checked(Checked).Disabled(Disabled == true).Data(Data ?? Pairs.None), Class, Size);
}
