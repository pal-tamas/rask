namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>NativeSelect</c>: the browser's own list. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
public sealed partial class UiNativeSelect : UiPlain
{
    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundNativeSelect<T> over = Ui.NativeSelect.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).Size(Size);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Drawn(Select.Of<string>().Id(Id).Name(Name).Aria(Aria).Attributes(Attributes).Data(Data ?? Pairs.None).Disabled(Disabled == true), Class, Size, Options(Children));

    // The browser's select marks the chosen one of its own options: a part of the kit hands it the option it is.
    internal static IEnumerable<Component?> Options(IEnumerable<Component?>? children) =>
        (children ?? []).Select(static child => child switch { UiNativeSelectOption option => option.Plain(), UiNativeSelectOptGroup group => group.Plain(), _ => child });
}
