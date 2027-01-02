using System.Collections.Immutable;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Where one half of the model surface, the aggregates or the read faces, opens its contexts outside any work and any
///     test's own database: what <c>Db.Configure</c> and <c>ReadDb.Configure</c> said.
/// </summary>
/// <remarks>
///     A container is one until it is disposed, and a flow goes on with the one that was configured in it, whichever came
///     later elsewhere. A flow that knows none has one to go to only while there is one. A factory handed over by itself
///     has no such end, so it is the whole process's until the next word.
/// </remarks>
internal sealed class ConfiguredDatabases
{
    private readonly AsyncLocal<DatabaseRoot?> _met = new();
    private ImmutableArray<Container> _containers = [];
    private Func<DbContext>? _factory;

    /// <summary>Whether anything was configured and is still there.</summary>
    public bool Any => _factory is not null || _containers.Length > 0;

    /// <summary>Whether several containers are there and nothing says which of them the calling flow belongs to.</summary>
    public bool IsTorn => Current is null && _containers.Length > 1;

    /// <summary>What the calling flow opens its contexts with, or null when it has none to go to.</summary>
    public Func<DbContext>? Current
    {
        get
        {
            var containers = _containers;
            if (_met.Value is { } met)
            {
                foreach (var container in containers)
                {
                    if (container.Root == met)
                    {
                        return container.Factory;
                    }
                }
            }

            return _factory ?? (containers is [var only] ? only.Factory : null);
        }
    }

    /// <summary>Everything a flow outside any work may open its contexts with.</summary>
    public IEnumerable<Func<DbContext>> All
    {
        get
        {
            if (_factory is { } factory)
            {
                yield return factory;
            }

            foreach (var container in _containers)
            {
                yield return container.Factory;
            }
        }
    }

    /// <summary>A container's database, for the calling flow and for whoever knows none. Not async, so the mark stays in the caller's flow.</summary>
    public void Use(DatabaseRoot root, Func<DbContext> factory)
    {
        var container = new Container(root, factory);
        ImmutableInterlocked.Update(ref _containers, static (all, one) => [.. all.Where(other => other.Root != one.Root), one], container);
        _factory = null;
        _met.Value = root;
        root.OnGone(() => ImmutableInterlocked.Update(ref _containers, static (all, gone) => all.RemoveAll(one => one.Root == gone), root));
    }

    /// <summary>A factory by itself: the whole process's, and the calling flow's.</summary>
    public void Use(Func<DbContext> factory)
    {
        _factory = factory;
        _met.Value = null;
    }

    /// <summary>Forgets everything that was configured.</summary>
    public void Reset()
    {
        _containers = [];
        _factory = null;
        _met.Value = null;
    }

    /// <summary>Forgets <paramref name="factory" />, if it is still the process's.</summary>
    public bool Forget(Func<DbContext> factory) =>
        ReferenceEquals(Interlocked.CompareExchange(ref _factory, null, factory), factory);

    private sealed record Container(DatabaseRoot Root, Func<DbContext> Factory);
}
