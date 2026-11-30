using System.Collections.Concurrent;
using System.ComponentModel;

namespace Rask.Cqrs;

/// <summary>
///     The entities a live page's query reads, process-wide: a save of one is announced (<see cref="DataChanged" />) so
///     every page reading it refetches — and a save of one nobody watches announces nothing.
/// </summary>
/// <remarks>Public only so Rask.Data can ask and Rask.Query can tell; an application does not call it.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LiveQueries
{
    private static readonly ConcurrentDictionary<string, int> Watched = new(StringComparer.Ordinal);

    /// <summary>Whether a live page watches the entity named <paramref name="entity" /> (its full name).</summary>
    /// <param name="entity">The entity's full name.</param>
    public static bool IsWatched(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return !Watched.IsEmpty && Watched.TryGetValue(entity, out var count) && count > 0;
    }

    /// <summary>Marks the entity named <paramref name="entity" /> watched until the returned handle is disposed.</summary>
    /// <param name="entity">The entity's full name.</param>
    /// <returns>Disposing it stops this watch.</returns>
    public static IDisposable Watch(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        Watched.AddOrUpdate(entity, 1, static (_, count) => count + 1);
        return new Release(entity);
    }

    private sealed class Release(string entity) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                Watched.AddOrUpdate(entity, 0, static (_, count) => Math.Max(0, count - 1));
            }
        }
    }
}
