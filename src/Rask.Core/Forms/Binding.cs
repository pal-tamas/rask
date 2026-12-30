using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Values;

namespace Rask.Core.Forms;

/// <summary>
///     The binding API a hand-written form control is built with: the <see cref="EditContext" /> a bound model
///     belongs to, the value⇄string convention a DOM value round-trips through, and the commit that marks a field
///     changed and touched and revalidates it. See <c>https://rask.sh/docs/guides/form-controls/</c>.
/// </summary>
/// <remarks>
///     A bound control resolves its binding while it renders — before the Form enters its children's scope — so
///     <see cref="EditContextScope" />'s current context is still null then; <see cref="ResolveBindingContext" />
///     falls back to the live render's per-model context, the same instance the Form later pushes. The handlers the
///     built-in Input/Textarea/Select bind with are internal (<c>BoundFieldHandlers</c>).
/// </remarks>
public static class Binding
{
    public static EditContext? ResolveBindingContext(object model)
    {
        // Public entry point: guard null up front (a custom control could pass an unresolved target)
        // rather than NREing deep inside GetOrCreateEditContext when a live context is current.
        ArgumentNullException.ThrowIfNull(model);
        return EditContextScope.Current ?? LiveRenderContext.Current?.GetOrCreateEditContext(model);
    }

    public static string DefaultInputType(Type propType)
    {
        ArgumentNullException.ThrowIfNull(propType);
        var held = ValueFields.HeldOr(propType);
        var t = Nullable.GetUnderlyingType(held) ?? held;
        if (t == typeof(bool))
        {
            return "checkbox";
        }

        if (t == typeof(byte) || t == typeof(sbyte)
                              || t == typeof(short) || t == typeof(ushort)
                              || t == typeof(int) || t == typeof(uint)
                              || t == typeof(long) || t == typeof(ulong)
                              || t == typeof(nint) || t == typeof(nuint)
                              || t == typeof(float) || t == typeof(double)
                              || t == typeof(decimal) || t == typeof(Half))
        {
            return "number";
        }

        if (t == typeof(DateTime) || t == typeof(DateTimeOffset))
        {
            return "datetime-local";
        }

        if (t == typeof(DateOnly))
        {
            return "date";
        }

        if (t == typeof(TimeOnly) || t == typeof(TimeSpan))
        {
            return "time";
        }

        return "text";
    }

    public static string FormatValue(object? value)
    {
        if (value is null)
        {
            return "";
        }

        // A code shows the value it is stored as; a value object a model holds as it is, the value it holds.
        if (value is Rask.Values.ICode code)
        {
            return FormatValue(code.Value);
        }

        if (value is Value && ValueFields.Of(value.GetType()) is { } held)
        {
            return FormatValue(held.Read(value));
        }

        return value switch
        {
            string s => s,
            // A moment is held in UTC and shown, as a person reads it, on the clocks of Clock.Zone.
            DateTime dt => AmbientClock.OnTheWall(dt).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            DateTimeOffset dto => AmbientClock.OnTheWall(dto).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly t => t.ToString("HH:mm", CultureInfo.InvariantCulture),
            TimeSpan ts => TimeOfDay(ts),
            decimal number => Unpadded(number).ToString(CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
    }

    // A decimal read from a database carries its column's scale — 35 is 35.0 from SQLite and 35.000000000 from a
    // decimal(18,9) — and the field showed it so. Dividing by one written with the most decimals a decimal holds
    // drops every trailing zero and changes nothing else: 35, 35.5, 0, -1.23, never an exponent.
    private const decimal OneAtFullScale = 1.0000000000000000000000000000m;

    internal static decimal Unpadded(decimal value) => value / OneAtFullScale;

    // A TimeSpan in a time input is a time of day, hh:mm. One that is none — a day or more, or negative — was written
    // "02:00" for 1.02:00 and "01:30" for -01:30, and a save wrote that back as the value: in the constant ("c")
    // spelling instead, which a time input shows empty rather than wrong, and a text input shows and reads back whole.
    private static string TimeOfDay(TimeSpan value) =>
        value >= TimeSpan.Zero && value < TimeSpan.FromDays(1)
            ? value.ToString(@"hh\:mm", CultureInfo.InvariantCulture)
            : value.ToString("c", CultureInfo.InvariantCulture);

    // Adds or removes an item in a bound ICollection<T> by a supplied comparer — the membership edit a
    // multi-select control performs on every toggle. When `include`, the item is added only if no element
    // already compares equal; otherwise the first comparer-equal element is removed. Removal targets that
    // exact matched instance because ICollection<T>.Remove uses the collection's own equality (value
    // equality for records, reference equality for most classes), which can differ from `comparer`.
    // Returns whether the collection changed. `comparer` defaults to EqualityComparer<T>.Default.
    public static bool SetCollectionMembership<T>(
        ICollection<T> collection, T item, bool include, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(collection);
        comparer ??= EqualityComparer<T>.Default;

        var present = TryFindMember(collection, item, comparer, out var match);

        if (include)
        {
            if (present)
            {
                return false;
            }

            collection.Add(item);
            return true;
        }

        if (!present)
        {
            return false;
        }

        collection.Remove(match!);
        return true;
    }

    private static bool TryFindMember<T>(IEnumerable<T> collection, T item, IEqualityComparer<T> comparer, out T? match)
    {
        using var found = collection.Where(existing => comparer.Equals(existing, item)).GetEnumerator();
        var present = found.MoveNext();
        match = present ? found.Current : default;
        return present;
    }

    // Commits a field change to the EditContext from a custom control's change handler: marks the field
    // changed and touched, then re-validates it. No-op when there is no ambient context (the control is
    // rendered outside a Form / live render). Mirrors what the bound Input/Select/Textarea handlers do, so
    // a hand-written control drives validation the same way. See https://rask.sh/docs/guides/forms/ §9.
    public static async Task NotifyAndValidateField(EditContext? ctx, FieldIdentifier field)
    {
        if (ctx is null)
        {
            return;
        }

        ctx.NotifyFieldChanged(field);
        ctx.NotifyFieldTouched(field);
        await ctx.ValidateField(field).ConfigureAwait(false);
    }

    // `afterBind` is the post-bind side-effect hook (typically populated from the `AfterBind` /
    // `AfterBindAsync` factory parameters on Input/Select/Textarea). It only fires when a parse
    // actually mutated the model, so the user never sees a stale value; we run it after
    // NotifyFieldChanged so validators that observe IsModified see the new state.
    public static Func<string, Task> StringSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool validateOnSet,
        Func<Task>? afterBind = null) =>
        BoundFieldHandlers.StringSetHandler(acc, ctx, fid, validateOnSet, afterBind, money: null);

    /// <summary>
    ///     The bound handler for a <c>&lt;select multiple&gt;</c> — the sibling of
    ///     <c>TouchAndValidateHandler</c> for a control that reports a whole selection rather
    ///     than one value.
    /// </summary>
    /// <remarks>
    ///     Set, never toggle, for the same reason <c>BoolSetHandler</c> sets: every change frame
    ///     carries the absolute selection, so the model re-syncs even if an intermediate render was
    ///     coalesced or missed. A membership edit built from a render-time snapshot cannot recover from a
    ///     one-step desync — see the note on that method.
    /// </remarks>
    public static Func<IReadOnlyList<string>, Task> MultiSelectSetHandler<T>(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid,
        Func<Task>? afterBind = null) =>
        async picked =>
        {
            var didBind = false;
            if (BoundFieldHandlers.TrySetSelection<T>(acc, picked))
            {
                ctx?.NotifyFieldChanged(fid);
                didBind = true;
            }

            if (didBind && afterBind is not null)
            {
                await afterBind().ConfigureAwait(false);
            }

            ctx?.NotifyFieldTouched(fid);
            if (ctx is not null)
            {
                await ctx.ValidateField(fid).ConfigureAwait(false);
            }
        };

    /// <summary>
    ///     Whether <typeparamref name="T" /> is a shape a bound <c>&lt;select multiple&gt;</c> can write.
    /// </summary>
    /// <remarks>
    ///     Deliberately a closed list of string collections rather than "any <c>IEnumerable&lt;E&gt;</c>
    ///     reached by reflection". The reflective version needs <c>MakeGenericType</c> and
    ///     <c>Array.CreateInstance</c>, both <c>RequiresDynamicCode</c> — they are IL3050 sites, and
    ///     <c>src/Rask.Site</c> has to publish with zero trim/AOT warnings. Every instantiation
    ///     below is written literally, so the AOT compiler can see all of them. A model that wants typed
    ///     elements binds <c>string[]</c> and converts, which is one line and stays trimmable.
    /// </remarks>
    public static bool IsBindableSelectionType<T>() =>
        typeof(T) == typeof(string[])
        || typeof(T) == typeof(List<string>)
        || typeof(T) == typeof(IReadOnlyList<string>)
        || typeof(T) == typeof(IReadOnlyCollection<string>)
        || typeof(T) == typeof(IList<string>)
        || typeof(T) == typeof(ICollection<string>)
        || typeof(T) == typeof(IEnumerable<string>)
        || typeof(T) == typeof(HashSet<string>);

    // Parses a DOM string value into the typed value of a controlled IFormControl<T> (the inverse of
    // FormatValue). Identity for string; enums and IParsable<T> types round-trip via the same parser the
    // bound setter uses. Takes a runtime Type so the caller's generic T carries no trimming annotation —
    // the parse demands are covered by the same DynamicDependency that preserves the bound model's members,
    // mirroring BoundFieldHandlers.TrySetTyped's suppressions for the bound-setter path. Returns false when raw can't be parsed.
    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "targetType is the declared value type of a typed form control; its enum/IParsable " +
                        "parse demands are covered by the same DynamicDependency that preserves the model's " +
                        "members, mirroring BoundFieldHandlers.TrySetTyped.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Same rationale as IL2067 — targetType flows to RouteValueParser.TryParse, which " +
                        "carries its own suppressions for the IParsable<T> probe.")]
    public static bool TryParseValue(Type targetType, string raw, out object? value)
    {
        var effective = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (effective.IsEnum)
        {
            return EnumText.TryParse(effective, raw, out value);
        }

        return RouteValueParser.TryParse(targetType, raw, out value);
    }
}
