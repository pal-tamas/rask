namespace Rask;

/// <summary>shadcn's <c>NativeSelect</c>: the browser's own list. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
/// <remarks>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
/// </remarks>
public sealed partial class UiNativeSelect : UiPlain
{
    /// <summary>How tall it is.</summary>
    public Ui.NativeSelectSize? Size { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundNativeSelect<T> over = Ui.NativeSelect.Bind(bind).Id(Id).Class(Class).Disabled(Disabled).Size(Size);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Frame(Select.Of<string>().Id(Id).Name(Name).Aria(Aria).Data(Pairs.With(Data, ("slot", "native-select"), ("size", Size is null ? "default" : "sm"))).Disabled(Disabled == true).Class(UiLook.NativeSelect)[Options(Children)], Size, Class);

    internal static Component Frame(Component select, Ui.NativeSelectSize? size, string? look) =>
        Markup.Div.Class(UiLook.NativeSelectWrapper, look).Data(("slot", "native-select-wrapper"), ("size", size is null ? "default" : "sm"))[
            select, Lucide.ChevronDown.Class(UiLook.NativeSelectIcon).Data("slot", "native-select-icon")
        ];

    // The browser's select marks the chosen one of its own options: a part of the kit hands it the option it is.
    internal static IEnumerable<Component?> Options(IEnumerable<Component?>? children) =>
        (children ?? []).Select(static child => child switch { UiNativeSelectOption option => option.Plain(), UiNativeSelectOptGroup group => group.Plain(), _ => child });
}
