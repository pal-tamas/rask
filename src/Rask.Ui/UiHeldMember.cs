using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask;

/// <summary>
///     A member a picker is bound to that holds what the picker chooses as something else: a day picker's
///     <c>DateTime</c> or <c>DateTime?</c>, a <see cref="Rask.Values.Day" /> or a <see cref="Rask.Values.Moment" /> value
///     object (<see cref="UiDayMembers" />), a datetime picker's <see cref="Rask.Values.Moment" /> value object
///     (<see cref="UiMomentMembers" />). The member is the field — its label, its rules, its messages — and is written in
///     its own type: a new day keeps the time of day the member held, and a value object's rules are asked as it is made.
/// </summary>
/// <typeparam name="TMember">The member's type.</typeparam>
/// <typeparam name="T">What the picker chooses: a <c>DateOnly</c>, a <c>DateTime</c> in UTC.</typeparam>
internal sealed class UiHeldMember<TMember, T> : UiPickerBinding<T>
    where T : struct
{
    private readonly LambdaExpression _bind;
    private readonly Func<TMember?, T?> _read;
    private readonly Func<TMember?, T, (TMember? Value, string? Refused)> _write;
    private readonly bool _holdsNone;

    /// <summary>A member read by <paramref name="read" /> and written by <paramref name="write" />.</summary>
    /// <param name="bind">The member.</param>
    /// <param name="read">What the member holds, as the picker chooses it; nothing when it holds none.</param>
    /// <param name="write">What the member holds for a new choice, made from what it held; or why its rules refuse that.</param>
    /// <param name="holdsNone">Whether the member can hold nothing: emptied, it is null; else it says it must be given.</param>
    /// <param name="bounds">The earliest and the latest day the member's own rules take.</param>
    /// <param name="moments">The earliest and the latest moment, in UTC, the member's own rules take.</param>
    internal UiHeldMember(
        Expression<Func<TMember?>> bind,
        Func<TMember?, T?> read,
        Func<TMember?, T, (TMember? Value, string? Refused)> write,
        bool holdsNone,
        (DateOnly? Min, DateOnly? Max) bounds = default,
        (DateTime? Min, DateTime? Max) moments = default)
    {
        (_bind, _read, _write, _holdsNone) = (bind, read, write, holdsNone);
        (Bounds, Moments) = (bounds, moments);
    }

    /// <inheritdoc />
    internal override (DateOnly? Min, DateOnly? Max) Bounds { get; }

    /// <inheritdoc />
    internal override (DateTime? Min, DateTime? Max) Moments { get; }

    /// <inheritdoc />
    internal override LambdaExpression Bound(IFormControl<T> control) => _bind;

    /// <inheritdoc />
    internal override (ExpressionAccessor.Accessor? Accessor, EditContext? Context, T Current) Resolve(IFormControl<T> control)
    {
        var accessor = ExpressionAccessor.Parse(_bind);
        var context = Binding.ResolveBindingContext(accessor.Target);
        if (context is not null)
        {
            // The member's own rules, with the picker's `.Validate(…)` asked of what it holds; every render, as
            // IFormControl<T>.RegisterValidator does, so a rule dropped goes.
            context.RegisterFieldValidator(
                accessor.Field,
                RequiredValue.Of(RaskValidation.RuleFor<TMember>(accessor.Field, Asked(control.Validate), accessor.UnderOptional), accessor),
                accessor.Getter);
            context.TrackBindingOwner(accessor.Field, accessor.Owner as Component ?? BindingConsumerRegistry.Resolve(control));
        }

        return (accessor, context, _read(Held(control, accessor)) ?? default);
    }

    /// <inheritdoc />
    internal override Task CommitAsync(IFormControl<T> control, ExpressionAccessor.Accessor? accessor, EditContext? context, T value)
    {
        // A picker emptied hands over nothing: the member holds none.
        if (EqualityComparer<T>.Default.Equals(value, default) || accessor is null)
        {
            return ClearAsync(control, accessor, context);
        }

        var (made, refused) = _write(Held(control, accessor), value);
        return refused is { } said
            ? UnreadAsync(control, accessor, context, value, said)
            : UiFormCommit.CommitAsync(control, accessor, context, value, made);
    }

    /// <inheritdoc />
    internal override Task ClearAsync(IFormControl<T> control, ExpressionAccessor.Accessor? accessor, EditContext? context) =>
        _holdsNone
            ? UiFormCommit.CommitAsync(control, accessor, context, default, null)
            : UnreadAsync(control, accessor, context, default, Rules.Required);

    /// <inheritdoc />
    internal override Task UnreadAsync(
        IFormControl<T> control, ExpressionAccessor.Accessor? accessor, EditContext? context, T shown, string said) =>
        UiFormCommit.UnreadHeldAsync(control, accessor, context, accessor is null ? null : Held(control, accessor), said);

    // What the member holds now: the model's, or what the reader chose and the session still holds.
    private static TMember? Held(IFormControl<T> control, ExpressionAccessor.Accessor accessor)
    {
        var held = control is Component drawn && PendingBinds.TryPeek(drawn, accessor.Field, out var chosen) ? chosen : accessor.Getter();
        return held is TMember member ? member : default;
    }

    // The picker's own rule, asked of what the member holds; an async one reads the field's token from the ambient
    // scope the form's check opens, as it would bound to the picker's own type.
    private Delegate? Asked(Validator<T>? validate) => validate?.Rule switch
    {
        Validate<T> rule => new Validate<TMember?>(member => rule(_read(member) ?? default)),
        Func<T, ValueTask<IEnumerable<string>>> rule => new Func<TMember?, ValueTask<IEnumerable<string>>>(member => rule(_read(member) ?? default)),
        _ => null,
    };
}
