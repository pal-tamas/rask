namespace Rask;

/// <summary>shadcn's <c>NativeSelect</c> over a member. With no options written, an enum or a code offers its own.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiNativeSelect")]
public sealed partial class UiBoundNativeSelect<T> : UiBound<T>
{
    /// <inheritdoc cref="UiNativeSelect.Size" />
    public Ui.NativeSelectSize? Size { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var select = Bind is { } bind ? Select.Bind(bind).Validate(Validate).AfterBind(AfterBind) : Select.Value(Value).OnChange(OnChange);
        return UiNativeSelect.Drawn(Said(select.Id(ControlId).Disabled(IsLocked).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy)), Class, Size, Children is null ? Own() : UiNativeSelect.Options(Children));
    }

    private IEnumerable<Component?> Own() =>
        OwnValues.Of(Bind, typeof(T), [Current()]).Select(static option => (Component?)UiNativeSelectOption.Drawn(Option.Value(Binding.FormatValue(option.Value)).Key(option.Label), null)[option.Label]);
}
