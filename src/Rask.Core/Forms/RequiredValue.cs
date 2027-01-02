using System.Collections;
using System.Runtime.CompilerServices;

namespace Rask.Core.Forms;

// A bound field whose member must be filled (RaskValidation.NeedOf: Filled) says Rules.Required of an empty value before
// any rule of its own is asked, whatever control draws it: a day picker never touched, a select never opened, a group
// with nothing ticked, a file never picked. It is the field's own rule, so it runs when the field's rules run — with the
// next action, at `.Live()` or `.Blur()`, and for every field on submit — and a rule written on the field is not asked
// about an empty value.
//
// The check reads the member's value as the member holds it, so a `DateOnly?` left null and a `DateOnly` left at its
// unset day are both empty, whatever type the control itself chooses in. One wrapper per rule, kept for as long as the
// rule is: a bound field registers on every render, and the rules it is handed are themselves kept.
internal static class RequiredValue
{
    private static readonly ConditionalWeakTable<Delegate, Delegate> Kept = [];

    private static readonly Validate<object?> Alone = static value => IsEmpty(value) ? [Rules.Required] : [];

    internal static Delegate? Of(Delegate? rule, ExpressionAccessor.Accessor bound)
    {
        if (RaskValidation.NeedOf(bound) != FieldNeed.Filled)
        {
            return rule;
        }

        return rule is null ? Alone : Kept.GetValue(rule, static rule => Before(rule));
    }

    // Nothing, blank text, no item, the unset day or moment a date control shows as empty, or a typed id at its default,
    // which names no row. A number at zero is a number, and a box left unticked is false: neither is empty.
    internal static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string text => string.IsNullOrWhiteSpace(text),
        DateOnly day => day == default,
        DateTime moment => moment == default,
        DateTimeOffset moment => moment == default,
        ICollection items => items.Count == 0,
        IEnumerable items => !Any(items),
        ValueType => TypedIds.IsUnset(value),
        _ => false,
    };

    private static bool Any(IEnumerable items)
    {
        var walk = items.GetEnumerator();
        try
        {
            return walk.MoveNext();
        }
        finally
        {
            (walk as IDisposable)?.Dispose();
        }
    }

    private static Delegate Before(Delegate rule) => DelegateValidator.IsAsync(rule)
        ? new Func<object?, ValueTask<IEnumerable<string>>>(value => IsEmpty(value)
            ? new ValueTask<IEnumerable<string>>([Rules.Required])
            : DelegateValidator.InvokeAsync(rule, value, Ambient.CancellationToken))
        : new Validate<object?>(value => IsEmpty(value) ? [Rules.Required] : DelegateValidator.InvokeSync(rule, value));
}
