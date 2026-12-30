using System.Runtime.CompilerServices;

namespace Rask;

/// <summary>What the time beside a day is asked: what it shows, and where it goes.</summary>
/// <param name="Day">The day there is.</param>
/// <param name="Time">Its time.</param>
/// <param name="Waiting">The time typed before there is a day.</param>
/// <param name="Locked">Whether it takes no input.</param>
/// <param name="Write">Takes the day and the time together, or nothing.</param>
/// <param name="Unread">Says under the field, with the next action, that the time has no day to stand on.</param>
internal sealed record DayTimeAsk(DateOnly? Day, TimeOnly? Time, StrongBox<TimeOnly?> Waiting, bool Locked, Func<string, Task> Write, Func<Task> Unread)
{
    internal static DayTimeAsk Of<T>(UiBound<T> control, EditContext? form, object? held, StrongBox<TimeOnly?> waiting, bool locked, Func<string, Task> write)
    {
        var (day, time) = ReaderDays.Parts(held);
        return new DayTimeAsk(day, time, waiting, locked, write, () =>
        {
            var (accessor, context, current) = FormCommit.Resolve(control);
            return FormCommit.UnreadAsync(control, accessor, context ?? form, current, RaskString.ValidationDate);
        });
    }
}
