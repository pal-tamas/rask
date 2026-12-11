using System.Globalization;
using Rask.Core.Live;

namespace Rask.Core;

/// <summary>
///     Mints the id an <see cref="ElementRef" /> carries (<c>data-rask-ref</c>, and a gesture's <c>"el"</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>At runtime, a random GUID</b> (32 lowercase hex): what every live session — server or browser —
///         mints, exactly as before. The id is a DOM handle, not a credential: nothing on the server acts on an
///         id the browser names back except to compare it with a ref the app already holds, so its
///         unpredictability is not what protects anything. It stays random anyway, so that no runtime id can
///         be the one a prerendered page carried.
///     </para>
///     <para>
///         <b>In a static prerender, a counter</b> — <c>p{seed:x8}-{n}</c>, the seed a hash of the page's
///         address and <c>n</c> the ref's place in the order the page constructed its refs. Two publishes of the
///         same commit write the same bytes, so a page keeps its ETag and a build cache can prove a publish
///         unchanged. Unique within the page (one counter per page), and disjoint from the runtime's ids: those
///         are hex only, and this one starts with <c>p</c> and carries a <c>-</c>. The browser's first frame
///         morphs the whole document, so a prerendered id is replaced by the live render's own and never
///         meets one.
///     </para>
///     <para>
///         The sequence is ambient (an <see cref="AsyncLocal{T}" />), and it is opened only by the static
///         pass (<see cref="RaskPrerender.RenderDocument" />, and <c>WasmPrerender</c> around the app's
///         construction). The render's <see cref="QuiescenceScope" /> carries it too, because a lifecycle
///         continuation runs where the flow was suppressed and would otherwise mint a random id mid-page.
///     </para>
/// </remarks>
internal static class ElementRefIds
{
    private static readonly AsyncLocal<Sequence?> _pinned = new();

    /// <summary>The prerender sequence this flow mints from, or null at runtime.</summary>
    internal static Sequence? Current => _pinned.Value ?? QuiescenceScope.Peek?.ElementRefIds;

    /// <summary>The next id: from the prerender sequence when one is open, else a random GUID.</summary>
    internal static string Next() => Current?.Next() ?? Guid.NewGuid().ToString("N");

    /// <summary>
    ///     Opens a deterministic sequence seeded by <paramref name="page" /> for this flow, until disposed. Inside an
    ///     open one it opens nothing, so the page's construction and its render share one counter.
    /// </summary>
    internal static IDisposable Prerender(string page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_pinned.Value is not null)
        {
            return Restore.Nothing;
        }

        _pinned.Value = new Sequence(Seed(page));
        return new Restore();
    }

    // FNV-1a over the UTF-16 code units: stable across processes and machines, which string.GetHashCode is not.
    internal static uint Seed(string page)
    {
        var hash = 2166136261u;
        foreach (var c in page)
        {
            hash = unchecked((hash ^ c) * 16777619u);
        }

        return hash;
    }

    /// <summary>One page's ids, in the order its refs were constructed.</summary>
    internal sealed class Sequence(uint seed)
    {
        private int _last;

        internal uint Seed { get; } = seed;

        internal string Next() =>
            string.Create(CultureInfo.InvariantCulture, $"p{Seed:x8}-{Interlocked.Increment(ref _last)}");
    }

    private sealed class Restore : IDisposable
    {
        internal static readonly IDisposable Nothing = new Empty();

        public void Dispose() => _pinned.Value = null;

        private sealed class Empty : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
