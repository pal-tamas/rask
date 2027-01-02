using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Values;

namespace Rask.Core.Forms;

// The handlers the built-in Input / Textarea / Select bind with, and the typed write every one of them ends in: parse
// what arrived, set the model, tell the EditContext. A hand-written control uses the public Binding surface instead.
internal static class BoundFieldHandlers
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
    internal static string? DefaultStep(Type propType)
    {
        ArgumentNullException.ThrowIfNull(propType);
        var held = ValueFields.HeldOr(propType);
        var t = Nullable.GetUnderlyingType(held) ?? held;
        return t == typeof(decimal) || t == typeof(double) || t == typeof(float) || t == typeof(Half)
            ? "any"
            : null;
    }

    internal static bool IsImmediateUpdateType(Type propType) =>
        ValueFields.HeldOr(propType) is var held && (Nullable.GetUnderlyingType(held) ?? held) == typeof(string);

    // Whether an <input> of this type is typed into, so that `.Blur()` and `.Debounce(…)` have a keystroke to
    // wait after. A checkbox, a radio, a file, a range and a colour are chosen, not typed: they commit on
    // `change` — with the next action, or as they are chosen once the chain names any timing step.
    internal static bool IsTypedInto(string? inputType) =>
        inputType is not ("checkbox" or "radio" or "file" or "range" or "color" or "hidden"
            or "button" or "submit" or "reset" or "image");

    // A field nobody can read the text of took what was typed and kept the old value without a word. Said as the field is drawn, and only where it is written:
    // one drawn read-only shows such a value all the same.
    private static void RefuseUnreadable(ExpressionAccessor.Accessor acc)
    {
        var type = ValueFields.HeldOr(acc.PropertyType);
        if (!RouteValueParser.CanParse(type))
        {
            throw Unreadable(type, $"The field of {acc.Target.GetType().Name}.{acc.Property.Name}");
        }
    }

    /// <summary>Throws where a control cannot hand its callback a <paramref name="type" /> read from text, and names the line to write.</summary>
    /// <exception cref="InvalidOperationException">Text cannot be read as <paramref name="type" />.</exception>
    internal static void RefuseUnreadable(Type type)
    {
        if (!RouteValueParser.CanParse(type))
        {
            throw Unreadable(type, "A control with an OnChange");
        }
    }

    private static InvalidOperationException Unreadable(Type type, string field)
    {
        var name = (Nullable.GetUnderlyingType(type) ?? type).Name;
        return new InvalidOperationException(
            $"{field} holds a {name}, and nothing can read a {name} from the text a reader types. If {name} is an IParsable<{name}>, write this line once as "
            + $"the app starts: RaskBinding.RegisterParsable<{name}>(); (a browser app compiled ahead of time cannot find it by itself). If it is not, give it that "
            + "interface, or bind a string and convert it.");
    }

    // Collapses a bound control's typed AfterBind callback into a
    // single non-generic Func<Task>? closure. Returns null when none is supplied so the
    // handler builders can stay on the cheap no-callback path. The closure reads the now-set
    // value back through acc.Getter() (handlers fire afterBind *after* TrySetTyped), so the
    // user's callback always sees the new value.
    internal static Func<Task>? BuildAfterBind<TProp>(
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

    /// <summary>Whether <paramref name="handler" /> writes what a bound field holds: one of the writes made here, of a secret (<see cref="SecretWrite" />) or not.</summary>
    internal static bool IsFieldWrite(Delegate handler) =>
        handler is Func<string, Task> && (handler.Target is SecretWrite || handler.Method.DeclaringType?.DeclaringType == typeof(BoundFieldHandlers));

    // As above, for a field that spells its number itself: an amount with its marks (MoneyMarks), a number in a text
    // field in the reader's culture (ReaderNumbers).
    internal static Func<string, Task> StringSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool validateOnSet,
        Func<Task>? afterBind, IFieldNumbers? money)
    {
        RefuseUnreadable(acc);
        return async raw =>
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

                // Stay quiet until the user (or a submit) has touched the field,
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
    }

    internal static Func<string, Task> TouchAndValidateHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool setOnChange,
        Func<Task>? afterBind = null) =>
        TouchAndValidateHandler(acc, ctx, fid, setOnChange, afterBind, money: null);

    // As above, for a field that spells its number itself: an amount with its marks (MoneyMarks), a number in a text
    // field in the reader's culture (ReaderNumbers).
    internal static Func<string, Task> TouchAndValidateHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, bool setOnChange,
        Func<Task>? afterBind, IFieldNumbers? money)
    {
        RefuseUnreadable(acc);
        return async raw =>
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
    }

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

    // Replace the bound collection wholesale rather than editing membership: every change frame carries
    // the absolute selection, so a replace is self-correcting where an add/remove built from a render-time
    // snapshot cannot recover from a one-step desync (the same reasoning as BoolSetHandler).
    internal static bool TrySetSelection<T>(ExpressionAccessor.Accessor acc, IReadOnlyList<string> picked)
    {
        if (!Binding.IsBindableSelectionType<T>())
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
    internal static Func<string, Task> BoolSetHandler(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid,
        Func<Task>? afterBind = null) =>
        async value =>
        {
            // Empty / unparseable → false (an unchecked box reports "false"); bool.TryParse
            // accepts "true"/"false" case-insensitively. Boxing the bool satisfies both
            // `bool` and `bool?` properties; null is never reproduced from the UI (HTML
            // checkboxes have no indeterminate state).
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

    // A value type other than bool, declared without `?`, on a field that must be filled: `int Floor`, `DateOnly Due`.
    private static bool CannotBeEmptied(ExpressionAccessor.Accessor acc) =>
        acc.PropertyType is { IsValueType: true } type && type != typeof(bool) && Nullable.GetUnderlyingType(type) is null
        && RaskValidation.NeedOf(acc) != FieldNeed.None;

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
        if (heldBack is null && raw.Length == 0 && ctx is not null && CannotBeEmptied(acc))
        {
            // Emptied, a member that cannot hold "nothing" keeps what it held, and the field says it is required — as
            // a value object's does (ValueBinding) — rather than passing its unset value off as the reader's answer.
            ctx.NoteUnread(fid, Rules.Required);
            return false;
        }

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
    // A day in a text field likewise, read as its reader writes one. Text that is none is unread, as a number the reader's culture cannot read is.
    private static bool TrySpellAmount(
        ExpressionAccessor.Accessor acc, EditContext? ctx, FieldIdentifier fid, IFieldNumbers money, ref string raw)
    {
        if (raw.Length == 0 || (money is not ReaderDays && !UnreadValue.IsNumeric(acc.PropertyType)))
        {
            return true;
        }

        if (money.Read(raw) is { } spelled)
        {
            raw = spelled;
            return true;
        }

        if ((money is ReaderDays ? RaskString.ValidationDate : UnreadValue.Unparsed(acc.PropertyType, string.Empty)) is { } sentence)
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
    // clock time of Clock.Zone. So it is read back on those clocks, by the one rule FromLocal follows, and held in UTC.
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
