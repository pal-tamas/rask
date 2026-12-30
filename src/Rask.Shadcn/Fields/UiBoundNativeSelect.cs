namespace Rask.Shadcn;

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
        return UiNativeSelect.Frame(
            select.Id(ControlId).Class(Look.NativeSelect).Data(("slot", "native-select"), ("size", Size is null ? "default" : "sm")).Disabled(IsLocked).Aria("describedby", FieldScope.For(ControlId)?.DescribedBy)[
                Children is null ? Own() : UiNativeSelect.Options(Children)],
            Size, Class);
    }

    private IEnumerable<Component?> Own() =>
        ((Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null) ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)))
            .Select(static option => (Component?)Option.Value(Convert.ToString(option.Value, CultureInfo.InvariantCulture)).Key(option.Label).Data("slot", "native-select-option")[option.Label]);
}
