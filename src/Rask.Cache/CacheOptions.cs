namespace Rask.Caching;

/// <summary>
/// Options for the cache. Its expired entries are pruned every 5 minutes by <c>CacheEntry</c>'s own <c>b.Prune(…)</c>,
/// configured with the other prunes: <c>Rask:Jobs:Prune:CacheEntry:Every</c>.
/// </summary>
/// <settings section="Rask:Cache" page="cache" says="for how long the cache keeps a value" />
public sealed class CacheOptions
{
    /// <summary>
    ///     Keeps an entry written with no lifetime for this long after it was last read, in place of <see cref="DefaultLifetime" />.
    /// </summary>
    public TimeSpan? DefaultSlidingExpiration { get; set; }

    /// <summary>How long an entry written with no lifetime is kept. Default 24 hours.</summary>
    public TimeSpan DefaultLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// The <c>JsonSerializerContext</c> cached values are serialized with — set it once in a trimmed or AOT app,
    /// <c>o.Json = AppJson.Default</c>, and every <c>Remember</c>/<c>Set</c>/<c>Get</c> stays as it is. <c>null</c>
    /// (the default) serializes with reflection, which an untrimmed app can.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? Json { get; set; }
}
