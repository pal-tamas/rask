namespace Rask.Values;

// What a DayRange or a MomentRange says against its two ends, each under its own member: a start left out is required,
// an end before the start is refused under `To`, naming the start as a person reads it.
internal static class RangeEnds
{
    internal static List<Problem>? Problems<T>(T? from, T? to, object? start)
        where T : struct, IComparable<T>
    {
        if (RowLoading.IsOn)
        {
            return null;
        }

        if (from is not { } first)
        {
            return [new Problem("From", ValueWords.Say(new ValueProblem(ValueProblemKind.Required)))];
        }

        return to is { } last && last.CompareTo(first) < 0
            ? [new Problem("To", ValueWords.Say(new ValueProblem(ValueProblemKind.EndBeforeStart, start)))]
            : null;
    }
}
