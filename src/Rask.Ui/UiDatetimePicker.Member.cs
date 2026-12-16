namespace Rask;

// Bound to a member that holds the moment as something else (UiDatetimePickerMoments): a value object. What `.Bind(…)`
// bound is kept as `.Choices(…)` is — no prop holds it — and ignored once a render binds a DateTime.
public sealed partial class UiDatetimePicker : ICarriesHandSteps
{
    private UiPickerBinding<DateTime>? _member;

    private protected override UiPickerBinding<DateTime> Binding => Bind is null && _member is { } member ? member : base.Binding;

    /// <summary>Binds the picker to <paramref name="member" />.</summary>
    internal UiDatetimePicker BindMember(UiPickerBinding<DateTime> member)
    {
        _member = member;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    void ICarriesHandSteps.CarryTo(Component kept)
    {
        if (kept is UiDatetimePicker other && _member is { } member)
        {
            other._member = member;
        }
    }
}
