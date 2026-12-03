using System.Runtime.InteropServices;

namespace Rask.Cqrs;

/// <summary>
///     One committed save, as both of the ways a session hears of it name it: the <see cref="DataChanged" /> published
///     process-wide, and the saving session's own <c>IDataChanges</c>.
/// </summary>
/// <remarks>
///     The writing session hears its own save twice, in an order the threads decide: the listener reading
///     <see cref="DataChanged" /> may run before or after the session is told directly. A query refetched by the first
///     must not be refetched by the second, so both carry this save's <see cref="Id" /> and a query acts on a change
///     once. Process-local by design: a change from another process (the wire) has none, and is matched by time alone.
/// </remarks>
/// <param name="Id">The save's number in this process, increasing; 0 for none.</param>
/// <param name="At">When the save committed.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct SavedChange(long Id, DateTimeOffset At)
{
    private static long _last;

    private static readonly AsyncLocal<SavedChange?> Telling = new();

    /// <summary>The save the code running now is telling its session about, if any.</summary>
    internal static SavedChange? Current => Telling.Value;

    /// <summary>The next save of this process, committed at <paramref name="at" />.</summary>
    /// <param name="at">When the save committed.</param>
    internal static SavedChange Next(DateTimeOffset at) => new(Interlocked.Increment(ref _last), at);

    /// <summary>Marks the code run until the result is disposed as telling the session about this save.</summary>
    internal Scope Tell()
    {
        var before = Telling.Value;
        Telling.Value = this;
        return new Scope(before);
    }

    /// <summary>Puts back the save that was being told before.</summary>
    [StructLayout(LayoutKind.Auto)]
    internal readonly struct Scope(SavedChange? before) : IDisposable
    {
        public void Dispose() => Telling.Value = before;
    }
}
