using Rask.Data;
using Rask.Values;

namespace Rask.Caching;

/// <summary>
/// A persisted cache entry: an opaque <see cref="Value"/> stored under <see cref="Key"/> until it expires.
/// Written and read by <see cref="RaskDistributedCache{TContext}"/> and pruned by its own <c>b.Prune(…)</c> (<c>Prune:CacheEntry</c>).
/// </summary>
/// <remarks>
/// The table carries a surrogate <c>Id</c> and keeps <see cref="Key"/> as a UNIQUE index. Nothing ever looked
/// this row up by primary key — every read is <c>Where(e =&gt; e.Key == key)</c> — and nothing holds a foreign
/// key to it, so the surrogate changes no lookup; it is what lets the row have a read face. No
/// <see cref="ISoftDeletes"/>: a soft-delete filter over a cache would hide entries the purge sweep is meant to
/// remove.
/// </remarks>
public sealed class CacheEntry : Aggregate<Guid>, IInfrastructure
{
    /// <summary>When the row was added: stamped by Rask on save, or by this package where it writes the row itself.</summary>
    public Timestamp CreatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>When the row last changed: stamped by Rask on every save that changes it.</summary>
    public Timestamp UpdatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>The cache key.</summary>
    public string Key { get; internal set; } = "";

    /// <summary>Starts an entry under <paramref name="key" />.</summary>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The bytes to cache.</param>
    /// <param name="expiresAt">When it stops being served.</param>
    /// <param name="savedAt">When it was written (UTC).</param>
    /// <param name="absoluteExpiration">Its absolute deadline, if it has one.</param>
    /// <param name="slidingSeconds">Its sliding window in seconds, if it has one.</param>
    public static CacheEntry For(
        string key,
        byte[] value,
        Timestamp expiresAt,
        DateTime savedAt,
        Timestamp? absoluteExpiration = null,
        double? slidingSeconds = null)
    {
        var entry = new CacheEntry
        {
            Key = key,
            Value = value,
            ExpiresAt = expiresAt,
            AbsoluteExpiration = absoluteExpiration,
            SlidingSeconds = slidingSeconds,
        };

        // This package writes its own rows and may be pointed at a DbContext that carries none of Rask's
        // interceptors, so the row times itself rather than hoping somebody else will.
        entry.CreatedAt = entry.UpdatedAt = Timestamp.Create(savedAt);
        return entry;
    }

    /// <summary>The cached bytes.</summary>
    public byte[] Value { get; internal set; } = [];

    /// <summary>The absolute moment the entry expires, or <c>null</c> when it has no absolute deadline.</summary>
    public Timestamp? AbsoluteExpiration { get; internal set; }

    /// <summary>The sliding window in seconds — each read within the window pushes <see cref="ExpiresAt"/> forward. <c>null</c> = no sliding.</summary>
    public double? SlidingSeconds { get; internal set; }

    /// <summary>
    /// The effective moment the entry stops being served: the earlier of the absolute expiry and the last
    /// read plus the sliding window (<see cref="Never"/> when the entry never expires). Drives both the
    /// read-time freshness check and the purge sweep.
    /// </summary>
    public Timestamp ExpiresAt { get; internal set; }

    /// <summary>The <see cref="ExpiresAt"/> of an entry that never expires: the last instant a <see cref="DateTime"/> holds, in UTC.</summary>
    public static Timestamp Never => Timestamp.At(DateTimeOffset.MaxValue);

}
