namespace Rask.Core.Live;

/// <summary>
///     The work a render gave up waiting for: kept as it was tracked, and put into words only when someone asks — a
///     printer refusing to print a page that has not settled — so a live page whose reads outlast a handler's budget
///     pays nothing for it.
/// </summary>
/// <param name="work">The batch the last wave waited on.</param>
/// <param name="waveCapReached">The render used every wave it had, rather than its time.</param>
internal sealed class StalledWork(IReadOnlyList<QuiescenceScope.Pending> work, bool waveCapReached)
{
    /// <summary>The render gave up because every wave started new work, not because its time ran out.</summary>
    public bool WaveCapReached { get; } = waveCapReached;

    /// <summary>
    ///     What was still out, one line per component and kind — <c>ShippingReport (OnMount or OnUpdated)</c>,
    ///     <c>ShippingRows (a Query read)</c> — in the order the render started it. Work with no component behind it is
    ///     counted on a line of its own.
    /// </summary>
    public IReadOnlyList<string> Describe()
    {
        // What is still running now; when it all finished in the moment since the wave gave up, what it gave up on.
        var open = work.Where(pending => !pending.Wrapped.IsCompleted).ToList();
        var named = open.Count > 0 ? open : [.. work];

        var lines = new List<string>();
        var anonymous = 0;
        foreach (var pending in named)
        {
            if (pending.Source is not { } source)
            {
                anonymous++;
                continue;
            }

            var line = $"{source.GetType().Name} ({(pending.Kind == PendingKind.Read ? "a Query read" : "OnMount or OnUpdated")})";
            if (!lines.Contains(line, StringComparer.Ordinal))
            {
                lines.Add(line);
            }
        }

        if (anonymous > 0)
        {
            lines.Add(anonymous == 1 ? "1 piece of work no component owns" : $"{anonymous} pieces of work no component owns");
        }

        return lines;
    }
}
