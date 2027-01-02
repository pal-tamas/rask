using System.Text.Json;
using Rask.Core.Live;

namespace Rask.Server;

/// <summary>
///     The form submits of a session that have arrived and are not done: one that arrives for a form whose submit is still
///     running, or waiting its turn, runs nothing — not now, and not after it.
/// </summary>
/// <remarks>
///     The browser holds a submitting form from the press to the answer (<c>rask-submitting.ts</c>), so none arrives from it.
///     This is the host's own word, for a client that let go early: handlers run one after another, so a second submit was
///     queued and saved a second time once the first was done. Told as the frame is read, for what counts is when it
///     came. A form is known by the handler id its submit names, which is its component's own for as long as it lives;
///     a submit by its <c>seq</c>, so one sent again on another connection is the same one.
/// </remarks>
internal sealed class SubmitsInFlight
{
    // A client that never lets its late submits reach their turn is not remembered without end.
    private const int MostLate = 256;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _running = new(StringComparer.Ordinal);
    private readonly HashSet<long> _late = [];

    /// <summary>
    ///     Notes the submits <paramref name="frame" /> carries — itself one, or a batch's events — as it is read. One no
    ///     newer than <paramref name="seen" /> has begun already: sent again, it holds nothing a second time.
    /// </summary>
    internal void Arrived(JsonElement frame, long seen)
    {
        lock (_gate)
        {
            if (frame.ValueKind != JsonValueKind.Array)
            {
                Note(frame, seen);
                return;
            }

            foreach (var entry in frame.EnumerateArray())
            {
                Note(entry, seen);
            }
        }
    }

    /// <summary>Whether <paramref name="entry" /> is a submit that came while its form's was still running.</summary>
    internal bool IsLate(JsonElement entry)
    {
        lock (_gate)
        {
            return IsSubmit(entry, out _, out var seq) && _late.Contains(seq);
        }
    }

    /// <summary>The submits <paramref name="frame" /> carries have run, or never will: their forms take the next.</summary>
    internal void Done(JsonElement frame)
    {
        lock (_gate)
        {
            if (frame.ValueKind != JsonValueKind.Array)
            {
                Forget(frame);
                return;
            }

            foreach (var entry in frame.EnumerateArray())
            {
                Forget(entry);
            }
        }
    }

    /// <summary>Whether <paramref name="frame" /> is a submit, or a batch with one in it.</summary>
    internal static bool Carries(JsonElement frame)
    {
        if (frame.ValueKind != JsonValueKind.Array)
        {
            return EventBatch.IsSubmit(frame);
        }

#pragma warning disable S3267 // every batch of events is asked: no enumerator is boxed, no closure made
        foreach (var entry in frame.EnumerateArray())
#pragma warning restore S3267
        {
            if (EventBatch.IsSubmit(entry))
            {
                return true;
            }
        }

        return false;
    }

    private void Note(JsonElement entry, long seen)
    {
        if (!IsSubmit(entry, out var id, out var seq) || seq <= seen)
        {
            return;
        }

        if (!_running.TryGetValue(id, out var first))
        {
            _running[id] = seq;
        }
        else if (first != seq && _late.Count < MostLate)
        {
            _late.Add(seq);
        }
    }

    private void Forget(JsonElement entry)
    {
        if (!IsSubmit(entry, out var id, out var seq))
        {
            return;
        }

        _late.Remove(seq);
        if (_running.GetValueOrDefault(id) == seq)
        {
            _running.Remove(id);
        }
    }

    // A submit with no seq is a client's that numbers nothing: it is taken as it comes, as its every event is.
    private static bool IsSubmit(JsonElement entry, out string id, out long seq)
    {
        (id, seq) = ("", 0);
        if (!EventBatch.IsSubmit(entry) || EventBatch.HandlerIdOf(entry) is not { } named
            || !entry.TryGetProperty("seq", out var numbered) || numbered.ValueKind != JsonValueKind.Number
            || !numbered.TryGetInt64(out seq))
        {
            return false;
        }

        id = named;
        return seq > 0;
    }
}
