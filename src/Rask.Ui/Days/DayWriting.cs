namespace Rask;

/// <summary>What the day fields write: a day, or a day and a time, in the spelling every date field is read in.</summary>
internal static class DayWriting
{
    /// <summary>
    ///     Writes <paramref name="spelled" /> (<c>2027-01-05</c>, <c>2027-01-05T10:30</c>, or nothing) as typed text is written: read as the member's type, made
    ///     through its value object's rules, and refused under the field where they refuse it.
    /// </summary>
    internal static async Task Write<T>(UiBound<T> control, EditContext? form, string spelled)
    {
        ReaderEdits.Note(control);
        var (accessor, context, _) = FormCommit.Resolve(control);
        if (accessor is null)
        {
            if (spelled.Length == 0)
            {
                await control.OnChange.Invoke(default!);
            }
            else if (BoundFieldHandlers.TryParseTyped(typeof(T), spelled, out var read) && read is T value)
            {
                await control.OnChange.Invoke(value);
            }

            return;
        }

        await BoundFieldHandlers.TouchAndValidateHandler(accessor, context ?? form, accessor.Field, true, BoundFieldHandlers.BuildAfterBind(accessor, control.AfterBind))(spelled);
        // A page that keeps the member itself says it elsewhere too.
        (accessor.Target as Component)?.StateHasChanged();
    }

    /// <summary>What picking <paramref name="day" /> writes to a <paramref name="member" />: a moment keeps its time, or starts at midnight; no day is nothing.</summary>
    internal static string Spelled(Type member, DateOnly? day, TimeOnly? time)
    {
        TimeOnly? kept = ReaderDays.AreMoments(member) ? time ?? TimeOnly.MinValue : null;
        return day is { } chosen ? ReaderDays.Spell(chosen, kept) : "";
    }

    /// <summary>The culture's long date without the weekday: <c>January 5, 2027</c>, <c>2027. január 5.</c>.</summary>
    internal static string Long(CultureInfo culture) => culture.DateTimeFormat.LongDatePattern.Replace("dddd", "", StringComparison.Ordinal).Trim(' ', ',');

    /// <summary>The last day a member takes, where its rule says it is not in the future.</summary>
    internal static DateOnly? Last(LambdaExpression? bound) =>
        bound is not null && RaskValidation.ShapeOf(ExpressionAccessor.Parse(bound)) is { } shape && (shape.NotAfterToday || shape.NotAfterNow) ? Clock.Today : null;
}
