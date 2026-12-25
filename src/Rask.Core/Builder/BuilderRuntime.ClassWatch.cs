using System.Runtime.InteropServices;

namespace Rask.Core;

public static partial class BuilderRuntime
{
    // A joined class's change report, held until the pass settles. `.Class("a").Class("b")` writes "a" first, which
    // differs from last pass's "a b" every time, so the ordinary per-write Track would dirty the component on every
    // render. Instead the value the pass STARTED from and the value it has reached so far are kept here, and
    // compared once, when the parent's Render() returns (DrainSlots).
    //
    // A watch exists only while those two differ at some write, so a lone `.Class(x)` that repeats last pass's
    // value never adds one — that path is a string compare. When none exists, the prop still holds the value the
    // pass started from, which is what lets a later join open a watch with the right Before. Per-thread and reused,
    // like the slot stack: the steady state allocates nothing.
    private record struct ClassWatchEntry(Component Target, ulong Bit, string? Before, string? After);

    [ThreadStatic]
    private static List<ClassWatchEntry>? _classWatches;

    // How many watch entries the scans of a flow have looked at: a test's measure of the work, which a quadratic settle
    // makes grow with the square of the cells instead of with the cells. Counted for the flow that asked
    // (CountClassWatchVisits), wherever its renders run, and never for another's; while nobody counts, a scan reads one
    // integer.
    private static readonly AsyncLocal<ClassWatchCount?> Counting = new();
    private static int _counting;

    /// <summary>
    ///     Counts the watch entries the class-watch scans of the calling flow visit — its renders, on whichever thread
    ///     they run — until the count is disposed. For tests.
    /// </summary>
    internal static ClassWatchCount CountClassWatchVisits()
    {
        var count = new ClassWatchCount(Counting.Value);
        Counting.Value = count;
        Interlocked.Increment(ref _counting);
        return count;
    }

    private static void Visited(long entries)
    {
        if (Volatile.Read(ref _counting) != 0 && Counting.Value is { } count)
        {
            count.Add(entries);
        }
    }

    // Once a thread's slots are all drained, every watch has been settled: each is opened for a slot's target and
    // settled with it. One still here belongs to no pass — and kept, the next pass on this pooled thread, another
    // host's, would scan it and hold its component.
    private static void DropOrphanedWatches()
    {
        var watches = _classWatches;
        if (watches is not { Count: > 0 })
        {
            return;
        }

        foreach (var watch in watches)
        {
            ClearClassMarks(watch.Target);
        }

        watches.Clear();
    }

    /// <summary>How many class-watch entries a flow's scans visited (<see cref="CountClassWatchVisits" />).</summary>
    internal sealed class ClassWatchCount(ClassWatchCount? previous) : IDisposable
    {
        private long _visits;
        private int _disposed;

        internal long Visits => Interlocked.Read(ref _visits);

        internal void Add(long entries) => Interlocked.Add(ref _visits, entries);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Counting.Value = previous;
                Interlocked.Decrement(ref _counting);
            }
        }
    }

    private static void WatchClass(Component target, ulong bit, string? before, string? after)
    {
        // A component with no watch open needs no look: the scan is only for a second write of the same pass, and
        // it finds that one at the tail, where the chain that is writing it left it.
        if (target.ClassWatchedInternal)
        {
            var watches = CollectionsMarshal.AsSpan(_classWatches);
            for (var i = watches.Length - 1; i >= 0; i--)
            {
                ref var watch = ref watches[i];
                if (ReferenceEquals(watch.Target, target) && watch.Bit == bit)
                {
                    Visited(watches.Length - i);
                    watch.After = after;
                    return;
                }
            }

            Visited(watches.Length);
        }

        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            (_classWatches ??= new List<ClassWatchEntry>()).Add(new ClassWatchEntry(target, bit, before, after));
            target.ClassWatchedInternal = true;
        }
    }

    // The provisional instance a Key step discarded: its watch moves to the kept one (CopyClass), and left here it
    // would never settle, holding the component for the life of the thread.
    private static void ForgetClass(Component target, ulong bit)
    {
        // Asked of the target first: a watched target has its watch on this thread's list, so whether a list exists — a
        // fact of the thread's history, not of this pass — is never what decides.
        if (!target.ClassWatchedInternal || _classWatches is not { } watches)
        {
            return;
        }

        for (var i = watches.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(watches[i].Target, target) && watches[i].Bit == bit)
            {
                Visited(watches.Count - i);
                watches.RemoveAt(i);
                return;
            }
        }

        Visited(watches.Count);
    }

    // Marks a drained component's open watches for the settle pass that follows the drain.
    private static bool MarkForSettling(Component target)
    {
        if (!target.ClassWatchedInternal)
        {
            return false;
        }

        target.ClassSettlingInternal = true;
        return true;
    }

    // Reports the change for every class prop of every marked component whose final value differs from where the
    // pass started, and drops their watches. One pass over the list for a whole drain: a pass per drained
    // component made a first render of n cells, each with a watch open, n x n.
    private static void SettleMarkedClasses()
    {
        var watches = _classWatches;
        if (watches is null)
        {
            return;
        }

        Visited(watches.Count);
        var write = 0;
        for (var read = 0; read < watches.Count; read++)
        {
            var watch = watches[read];
            if (!watch.Target.ClassSettlingInternal)
            {
                watches[write++] = watch;
                continue;
            }

            if (!string.Equals(watch.Before, watch.After, StringComparison.Ordinal))
            {
                watch.Target.MarkEntryPropsChangedInternal();
            }
        }

        watches.RemoveRange(write, watches.Count - write);
    }

    // A drained component has no watch left open: settled, or never opened.
    private static void ClearClassMarks(Component target)
    {
        target.ClassWatchedInternal = false;
        target.ClassSettlingInternal = false;
    }
}
