using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Values;

namespace Rask.Core.Forms;

// Shared building blocks for the Expression-driven `Bind` on Input / Textarea / Select.
// A bound control resolves its binding while it renders — before HtmlSerializer enters the
// Form's EnterChildrenScope — so EditContextScope.Current is still null at that point.
// ResolveBindingContext falls back to LiveRenderContext.GetOrCreateEditContext (keyed
// by model reference), which yields the same instance Form will later push, so per-
// field NotifyFieldChanged / ValidateField from input handlers land in the right context.
// Public surface: ResolveBindingContext and FormatValue are the two members consumers need to build
// custom form-bound controls (see the MultiSelect sample). The remaining members are binding plumbing
// shared by Input/Textarea/Select.
public static class BindingHelpers
{
    // Determines whether an empty form value should round-trip to `null`. Value types use
    // Nullable<T>; reference types (notably `string?`) carry C# nullable-annotation metadata
    // that NullabilityInfoContext reads off the PropertyInfo. Unknown (NRT disabled in the
    // model's compilation context) is treated as non-nullable, matching pre-NRT behavior.
    private static readonly NullabilityInfoContext _nullabilityCtx = new();

    // Memoizes the (reference-type) nullable-annotation verdict per PropertyInfo. The verdict is a
    // pure function of the stable PropertyInfo, and NullabilityInfoContext is both reflection-heavy
    // and not thread-safe (hence the lock around Create). Caching keeps the lock off the steady-state
    // bind path — it's only ever taken once per property, on the first empty-value bind to it.
    private static readonly ConcurrentDictionary<PropertyInfo, bool> _refTypeNullableCache = new();

    public static EditContext? ResolveBindingContext(object model)
    {
        // Public entry point: guard null up front (a custom control could pass an unresolved target)
        // rather than NREing deep inside GetOrCreateEditContext when a live context is current.
        ArgumentNullException.ThrowIfNull(model);
        return EditContextScope.Current ?? LiveRenderContext.Current?.GetOrCreateEditContext(model);
    }

    // Picks the <input type=…> attribute from the bound property's CLR type. Every numeric
    // primitive that .NET ships an IParsable<T> for maps to "number" so the browser supplies
    // the native numeric keypad and increment buttons; the actual round-trip through
    // RouteValueParser uses T.TryParse(raw, InvariantCulture, out) so the parse side is
    // already polymorphic across the whole set.
    /// <summary>
    /// The <c>step</c> a numeric input needs by default, or <see langword="null"/> when the HTML default is
    /// right.
    /// </summary>
    /// <remarks>
    /// HTML's default is <c>step="1"</c>, so an <c>&lt;input type="number"&gt;</c> bound to a fractional
    /// type makes the <b>browser's own constraint validation</b> reject a value like <c>42.50</c> and
    /// refuse to fire submit. Nothing throws and no validation message renders — the form simply does
    /// nothing, which reads as the framework being broken rather than an attribute being missing.
    /// Integral types keep the implicit <c>step="1"</c>: there, whole numbers are the constraint you want.
    /// </remarks>
    public static string? DefaultStep(Type propType)
    {
        ArgumentNullException.ThrowIfNull(propType);
        var held = ValueFields.HeldOr(propType);
        var t = Nullable.GetUnderlyingType(held) ?? held;
        return t == typeof(decimal) || t == typeof(double) || t == typeof(float) || t == typeof(Half)
            ? "any"
            : null;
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

    public static bool IsImmediateUpdateType(Type propType) =>
        ValueFields.HeldOr(propType) is var held && (Nullable.GetUnderlyingType(held) ?? held) == typeof(string);

    // Whether an <input> of this type is typed into, so that `.Blur()` and `.Debounce(…)` have a keystroke to
    // wait after. A checkbox, a radio, a file, a range and a colour are chosen, not typed: they commit on
    // `change` — with the next action, or as they are chosen once the chain names any timing step.
    internal static bool IsTypedInto(string? inputType) =>
        inputType is not ("checkbox" or "radio" or "file" or "range" or "color" or "hidden"
            or "button" or "submit" or "reset" or "image");

    public static string FormatValue(object? value)
    {
        if (value is null)
        {
            return "";
        }

        // A value object a model holds as it is shows the value it holds.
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
    // a hand-written control drives validation the same way. See docs/forms.md §9.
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

    // Collapses a bound control's typed AfterBind callback into a
    // single non-generic Func<Task>? closure. Returns null when none is supplied so the
    // handler builders can stay on the cheap no-callback path. The closure reads the now-set
    // value back through acc.Getter() (handlers fire afterBind *after* TrySetTyped), so the
    // user's callback always sees the new value.
    public static Func<Task>? BuildAfterBind<TProp>(
        ExpressionAccessor.Accessor acc,
        Callback<TProp> hook)
    {
        if (!hook.HasValue)
        {
            return null;
        }

        return () =>
        {
            var v = (TProp)acc.Getter()!;
            return hook.Invoke(v).AsTask();
        };
    }

    // `afterBind` is the post-bind side-effect hook (typically populated from the `AfterBind` /
    // `AfterBindAsync` factory parameters on Input/Select/Textarea). It only fires when a parse
    // actually mutated the model, so the user never sees a stale value; we run it after
    // NotifyFieldChanged so validators that observe IsModified see the new state.
    public static Func<string, Task> StringSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool validateOnSet,
        Func<Task>? afterBind = null) =>
        StringSetHandler(acc, ctx, fid, validateOnSet, afterBind, money: null);

    // As above, for a field that spells its number itself: an amount with its marks (MoneyMarks), a number in a text
    // field in the reader's culture (ReaderNumbers).
    internal static Func<string, Task> StringSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool validateOnSet,
        Func<Task>? afterBind, IFieldNumbers? money) =>
        async raw =>
        {
            if (!TryBind(acc, ctx, fid, raw, money))
            {
                return;
            }


            // The value is still being typed: a store's rules wait for the change, whatever validates the
            // field from here — the line below, or an AfterBind that lays the value into a mask.
            ctx?.TypingInto(fid);
            try
            {
                if (afterBind is not null)
                {
                    await afterBind().ConfigureAwait(false);
                }

                // Blazor parity: stay quiet until the user (or a submit) has touched the field,
                // then re-validate on every keystroke so a correction clears the message
                // without needing a blur to trigger the change event.
                if (ctx is not null && (validateOnSet || ctx.IsTouched(fid)))
                {
                    await ctx.ValidateField(fid).ConfigureAwait(false);
                }
            }
            finally
            {
                ctx?.TypingDone();
            }
        };

    public static Func<string, Task> TouchAndValidateHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool setOnChange,
        Func<Task>? afterBind = null) =>
        TouchAndValidateHandler(acc, ctx, fid, setOnChange, afterBind, money: null);

    // As above, for a field that spells its number itself: an amount with its marks (MoneyMarks), a number in a text
    // field in the reader's culture (ReaderNumbers).
    internal static Func<string, Task> TouchAndValidateHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool setOnChange,
        Func<Task>? afterBind, IFieldNumbers? money) =>
        async raw =>
        {
            var didBind = setOnChange && TryBind(acc, ctx, fid, raw, money);
            if (KeepTidied(acc))
            {
                ctx?.NotifyFieldChanged(fid);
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

    // A text field whose value object tidies its text (FieldShape.Normalize, a record that overrides Normalize) holds the
    // text as that value object keeps it once the reader leaves it — on the change, never at a keystroke, so nothing is
    // rewritten under the caret — and the next render shows it, as no browser can run the record's C#. A text the tidying
    // leaves blank is no text: null, unless the field keeps an emptied text as "".
    private static bool KeepTidied(ExpressionAccessor.Accessor acc)
    {
        if (acc.PropertyType != typeof(string) || acc.Getter() is not string typed || string.IsNullOrWhiteSpace(typed) ||
            RaskValidation.ShapeOf(acc) is not { Normalize: { } normalize } shape)
        {
            return false;
        }

        var kept = normalize(typed);
        if (string.Equals(kept, typed, StringComparison.Ordinal))
        {
            return false;
        }

        acc.Setter(kept.Length == 0 && !shape.KeepEmpty && IsNullableProperty(acc.Property, null, acc.PropertyType) ? null : kept);
        return true;
    }

    // What a field that is not sent at every keystroke hears of the typing: its first keystroke, and only
    // while a message shows under it or a failure told under another field marks it. The message is about a
    // value the reader is already correcting, so it goes; no rule runs. Null — no handler, no attribute — for
    // a field with nothing to clear.
    internal static Action? ClearOnEditHandler(EditContext? ctx, FieldIdentifier fid) =>
        ctx is not null && ctx.IsInvalid(fid) ? () => ctx.ClearMessages(fid) : null;

    /// <summary>
    ///     The bound handler for a <c>&lt;select multiple&gt;</c> — the sibling of
    ///     <see cref="TouchAndValidateHandler(ExpressionAccessor.Accessor, EditContext?, FieldIdentifier, bool, Func{Task}?)" /> for a control that reports a whole selection rather
    ///     than one value.
    /// </summary>
    /// <remarks>
    ///     Set, never toggle, for the same reason <see cref="BoolSetHandler" /> sets: every change frame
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
            if (TrySetSelection<T>(acc, picked))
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

    // Replace the bound collection wholesale rather than editing membership: every change frame carries
    // the absolute selection, so a replace is self-correcting where an add/remove built from a render-time
    // snapshot cannot recover from a one-step desync (the same reasoning as BoolSetHandler).
    private static bool TrySetSelection<T>(ExpressionAccessor.Accessor acc, IReadOnlyList<string> picked)
    {
        if (!IsBindableSelectionType<T>())
        {
            return false;
        }

        // `public List<string> Tags { get; } = [];` is the ordinary way to declare one of these, and it
        // has no setter — so refill the collection the model already owns. Checked first, not as a
        // fallback, because assigning over a settable property is fine either way while calling a
        // missing setter is not.
        if (acc.Property.SetMethod is null)
        {
            if (acc.Getter() is not ICollection<string> existing || existing.IsReadOnly)
            {
                return false;
            }

            existing.Clear();
            foreach (var v in picked)
            {
                existing.Add(v);
            }

            return true;
        }

        // Built from the property's DECLARED type, never from T. The two disagree whenever the type
        // argument is stated rather than inferred -- `Select.Bind<ICollection<string>>(() => m.Tags)`
        // over a `List<string> Tags` gives T = ICollection<string>, because ExpressionAccessor.Parse
        // strips the Convert node the compiler inserted. T is what the CHAIN accepts; the property is
        // what acc.Setter has to assign to, and only the latter decides what will fit.
        //
        // Every instantiation stays written literally, for the AOT reason IsBindableSelectionType
        // documents: no Array.CreateInstance, no MakeGenericType.
        var declared = acc.PropertyType;
        object value;
        if (declared == typeof(string[]))
        {
            value = picked.ToArray();
        }
        else if (declared == typeof(HashSet<string>) || declared == typeof(ISet<string>)
                                                     || declared == typeof(IReadOnlySet<string>))
        {
            value = new HashSet<string>(picked, StringComparer.Ordinal);
        }
        else
        {
            // A list satisfies everything else the chain can bind: List<string> itself and the
            // IList / ICollection / IEnumerable / IReadOnlyList / IReadOnlyCollection interfaces it
            // implements. An ARRAY would satisfy those interfaces too, which is what the code here used
            // to build -- but it is fixed-size, so a later Add on a property typed as one of them
            // throws. A list is the strictly better answer for the same assignment.
            value = new List<string>(picked);
        }

        acc.Setter(value);
        return true;
    }

    // Checkbox binding sets the model to the checkbox's actual checked state reported by
    // the client (rask.js sends "true"/"false" for type=checkbox), rather than flipping a
    // state captured at render time. Setting (not toggling) makes the binding self-
    // correcting: every change event carries the absolute checked state, so the model
    // re-syncs to the live checkbox even if an intermediate render/diff was coalesced or
    // missed. The prior blind-toggle (acc.Setter(!wasChecked)) could not recover from a
    // one-step desync between el.checked and the server model — once drifted it kept
    // inverting, which surfaced as the checkbox "sticking" after a few clicks once those
    // clicks started shipping diffs (which don't re-base an unchanged checked attribute)
    // instead of full HTML (whose morph re-based it every time).
    public static Func<string, Task> BoolSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid,
        Func<Task>? afterBind = null) =>
        async value =>
        {
            // Empty / unparseable → false (an unchecked box reports "false"); bool.TryParse
            // accepts "true"/"false" case-insensitively. Boxing the bool satisfies both
            // `bool` and `bool?` properties; null is never reproduced from the UI (HTML
            // checkboxes have no indeterminate state — matches Blazor's <input type=checkbox>).
            acc.Setter(bool.TryParse(value, out var b) && b);
            ctx?.NotifyFieldChanged(fid);
            if (afterBind is not null)
            {
                await afterBind().ConfigureAwait(false);
            }

            ctx?.NotifyFieldTouched(fid);
            if (ctx is not null)
            {
                await ctx.ValidateField(fid).ConfigureAwait(false);
            }
        };

    // Writes what arrived to the model and says the field changed. Text the member cannot hold — a fraction
    // for a whole number, a number too large, a date that does not exist — leaves the model as it was, and
    // must not pass for it: the form says under the field what it could not read (UnreadValue), and until a
    // value arrives that it can, no rule is asked about the old one and no save goes through. The same for
    // text the browser held back and reported as an empty field (UnreadInput): it is not an empty field.
    private static bool TryBind(ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, string raw, IFieldNumbers? money)
    {
        if (money is not null && !TrySpellAmount(acc, ctx, fid, money, ref raw))
        {
            return false;
        }

        if (ValueFields.Of(acc.PropertyType) is { } value)
        {
            return ValueBinding.TryBind(acc, ctx, fid, raw, value);
        }

        var heldBack = UnreadInput.Current is { } input ? UnreadValue.HeldBack(acc.PropertyType, input) : null;
        if (heldBack is null && TrySetTyped(acc, raw))
        {
            ctx?.NotifyFieldChanged(fid);
            return true;
        }

        if ((heldBack ?? UnreadValue.Unparsed(acc.PropertyType, raw)) is { } sentence)
        {
            ctx?.NoteUnread(fid, sentence);
        }

        return false;
    }

    // An amount is read with the field's own marks, and handed on in the one spelling every culture leaves alone.
    // Text that is no amount is unread, as a number the reader's culture cannot read is.
    private static bool TrySpellAmount(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, IFieldNumbers money, ref string raw)
    {
        if (raw.Length == 0 || !UnreadValue.IsNumeric(acc.PropertyType))
        {
            return true;
        }

        if (money.Read(raw) is { } spelled)
        {
            raw = spelled;
            return true;
        }

        if (UnreadValue.Unparsed(acc.PropertyType, string.Empty) is { } sentence)
        {
            ctx?.NoteUnread(fid, sentence);
        }

        return false;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "acc.PropertyType is the model property's static type; if the user marks the [RouteParam]/" +
                        "[QueryParam] / form-bound property correctly (RASK011 enforces IParsable<T> or string), " +
                        "TryParse's IL2060/IL2070 demands are met by the same DynamicDependency that preserves " +
                        "the page/model's public members. Activator.CreateInstance(t) on the empty-input path is " +
                        "only reached for value types and returns a zero-initialised instance without invoking a " +
                        "constructor, so it carries no member-access demand.")]
    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "Same rationale as IL2072 above — the value-type default path uses Activator.CreateInstance " +
                        "on acc.PropertyType, which the trimmer cannot prove is a value type at compile time.")]
    private static bool TrySetTyped(ExpressionAccessor.Accessor acc, string raw)
    {
        var t = acc.PropertyType;
        var underlying = Nullable.GetUnderlyingType(t);
        if (string.IsNullOrEmpty(raw))
        {
            if (IsNullableProperty(acc.Property, underlying, t))
            {
                // [DisplayFormat(ConvertEmptyStringToNull = false)]: an emptied text is "", as .NET's binders keep it.
                acc.Setter(t == typeof(string) && RaskValidation.ShapeOf(acc) is { KeepEmpty: true } ? "" : null);
                return true;
            }

            // Non-nullable value type: empty raw maps to default(T) so the user can clear a
            // number/date/enum input. Without this, IParsable<T>.TryParse("") fails, the model
            // keeps its prior value, and the next render snaps the cleared input back to it.
            // Non-nullable reference types (string with non-nullable NRT) fall through —
            // RouteValueParser returns "" verbatim for string.
            if (t.IsValueType)
            {
                acc.Setter(Activator.CreateInstance(t));
                return true;
            }
        }

        if ((underlying ?? t) == typeof(DateTimeOffset))
        {
            return TrySetMoment(acc, raw);
        }

        return TryParseTyped(t, raw, out var parsed) && Set(acc, parsed);
    }

    // Text that is not empty, read as the type: an enum by its name, a number in the one spelling the parsers know,
    // anything else through its IParsable<T>. What a bound member and the value a value object holds are read with.
    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "As TrySetTyped: t is a bound member's declared type, or the value a value object holds.")]
    internal static bool TryParseTyped(Type t, string raw, out object? parsed)
    {
        // Enum.TryParse needs the unwrapped type — Nullable<TEnum>.IsEnum is false, so a
        // nullable enum would otherwise fall through to RouteValueParser, which only
        // probes IParsable<T> (enums don't expose it through reflection's interface table).
        var effective = Nullable.GetUnderlyingType(t) ?? t;
        if (effective == typeof(DateTime))
        {
            var read = TryMoment(raw, out var utc);
            parsed = read ? utc : null;
            return read;
        }

        if (effective.IsEnum)
        {
            return EnumText.TryParse(effective, raw, out parsed);
        }

        // A number is read in the one spelling the parsers know (NumberText), never as the reader spelled it.
        if (UnreadValue.IsNumeric(effective))
        {
            if (NumberText.Invariant(raw) is not { } spelled)
            {
                parsed = null;
                return false;
            }

            raw = spelled;
        }

        // `1e3` is a number to the browser, and to a double: a whole number and a decimal read it written out.
        return (RouteValueParser.TryParse(t, raw, out parsed)
                || (NumberText.WrittenOut(raw) is { } plain && RouteValueParser.TryParse(t, plain, out parsed)))
               && UnreadValue.IsFinite(parsed);
    }

    // A datetime-local input sends a clock time with no offset ("2026-11-19T10:00"), as FormatValue showed it: the
    // clock time of Clock.Zone. So it is read back on those clocks, by the one rule FromWall follows, and held in UTC.
    private static bool TrySetMoment(ExpressionAccessor.Accessor acc, string raw) =>
        TryMoment(raw, out var utc) && Set(acc, new DateTimeOffset(utc));

    // Text a person typed or a datetime-local input sent, as the UTC instant it names: one without an offset is a
    // wall-clock time of Clock.Zone, one with an offset (or a Z) the instant it says.
    private static bool TryMoment(string raw, out DateTime utc)
    {
        utc = default;
        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var clock))
        {
            return false;
        }

        if (clock.Kind != DateTimeKind.Unspecified)
        {
            utc = clock.ToUniversalTime();
            return true;
        }

        utc = WallClock.ToUtc(clock, AmbientClock.Zone);
        return true;
    }

    private static bool Set(ExpressionAccessor.Accessor acc, object? value)
    {
        acc.Setter(value);
        return true;
    }

    // Parses a DOM string value into the typed value of a controlled IFormControl<T> (the inverse of
    // FormatValue). Identity for string; enums and IParsable<T> types round-trip via the same parser the
    // bound setter uses. Takes a runtime Type so the caller's generic T carries no trimming annotation —
    // the parse demands are covered by the same DynamicDependency that preserves the bound model's members,
    // mirroring TrySetTyped's suppressions for the bound-setter path. Returns false when raw can't be parsed.
    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "targetType is the declared value type of a typed form control; its enum/IParsable " +
                        "parse demands are covered by the same DynamicDependency that preserves the model's " +
                        "members, mirroring TrySetTyped.")]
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

    internal static bool IsNullableProperty(PropertyInfo prop, Type? underlying, Type type)
    {
        if (underlying is not null)
        {
            return true;
        }

        if (type.IsValueType)
        {
            return false;
        }

        return _refTypeNullableCache.GetOrAdd(prop, static p =>
        {
            lock (_nullabilityCtx)
            {
                return _nullabilityCtx.Create(p).WriteState == NullabilityState.Nullable;
            }
        });
    }

    // Whether a generic property's one type argument is declared nullable: `Change<Opening?>`, whose value may be taken away.
    internal static bool IsNullableTypeArgument(PropertyInfo prop)
    {
        lock (_nullabilityCtx)
        {
            return _nullabilityCtx.Create(prop).GenericTypeArguments is [{ ReadState: NullabilityState.Nullable }];
        }
    }
}
