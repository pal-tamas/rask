namespace Rask.Core.Forms;

/// <summary>
///     A control that another draws as one of its parts — the day and the time of one moment — and that hands what it cannot
///     take to that one: a date half typed, a time outside its limits. Bound to nothing of its own, it has no field to say it
///     under; the control it is part of has.
/// </summary>
internal interface IRelaysUnread
{
    /// <summary>Hears what the part would have said under its field, in the reader's language. Unset, nothing is said.</summary>
    Func<string, Task>? Relay { get; }
}
