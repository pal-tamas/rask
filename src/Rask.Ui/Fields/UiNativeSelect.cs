namespace Rask;

/// <summary>shadcn's <c>NativeSelect</c>: the browser's own list. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiNativeSelect : UiPlain
{
    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundNativeSelect<T> over = Ui.NativeSelect.Bind(bind).Id(Id).Class(Class).Disabled(Disabled).Size(Size);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Drawn(Select.Of<string>().Id(Id).Name(Name).Aria(Aria).Data(Data ?? Pairs.None).Disabled(Disabled == true), Class, Size, Options(Children));

    // The browser's select marks the chosen one of its own options: a part of the kit hands it the option it is.
    internal static IEnumerable<Component?> Options(IEnumerable<Component?>? children) =>
        (children ?? []).Select(static child => child switch { UiNativeSelectOption option => option.Plain(), UiNativeSelectOptGroup group => group.Plain(), _ => child });
}
