using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Core.Routing;

/// <summary>
///     One route table: the registrations it holds, the trees built from them, and the not-found page it falls back to.
/// </summary>
/// <remarks>
///     <para>
///         The process has one (<see cref="Process" />), which the generated per-assembly initializers fill through
///         <see cref="RouteRegistry" /> — the routes the code declares. A host reads the one it was built with (a DI
///         singleton: the process's, unless the flow that built it had a table of its own), and a test gets one of its
///         own (<see cref="Isolate" />) instead of rewriting the process's under every test beside it.
///     </para>
///     <para>
///         <see cref="Current" /> is the one the work in progress reads: the flow's own, else its host's, else the
///         process's. While no flow and no host has a table of its own, that is one field read.
///     </para>
/// </remarks>
internal sealed class RouteTable : IDisposable
{
    private static int _versions;

    // How many flows have a table of their own, and whether any host was built with one (sticky).
    private static int _flows;
    private static int _hostsOwn;

    private static readonly AsyncLocal<RouteTable?> InFlow = new();

    private readonly RouteTable? _previous;
    private readonly bool _isolated;
    private int _disposed;

    private RouteTable()
    {
    }

    private RouteTable(RouteTable? previous)
    {
        _previous = previous;
        _isolated = true;
    }

    /// <summary>The process's table: what the code declares.</summary>
    internal static RouteTable Process { get; } = new();

    /// <summary>The table the work in progress reads: the flow's, else its host's, else the process's.</summary>
    internal static RouteTable Current
    {
        get
        {
            if ((Volatile.Read(ref _flows) | Volatile.Read(ref _hostsOwn)) == 0)
            {
                return Process;
            }

            return InFlow.Value
                   ?? Ambient.Services?.GetService(typeof(RouteTable)) as RouteTable
                   ?? Process;
        }
    }

    /// <summary>
    ///     The table a host being built now reads — the building flow's own, else the process's — counted when it is not
    ///     the process's, so the reads of the process start to look for the host's.
    /// </summary>
    internal static RouteTable ForHost()
    {
        var table = InFlow.Value ?? Process;
        if (!ReferenceEquals(table, Process))
        {
            Volatile.Write(ref _hostsOwn, 1);
        }

        return table;
    }

    /// <summary>
    ///     A table of the calling flow's own — the test that calls it, what it awaits and the hosts it builds — until it is
    ///     disposed: empty, or holding what the process's holds now when <paramref name="withTheProcess" />.
    /// </summary>
    /// <remarks>Not async, so it binds the flow of whatever calls it: a test method, or a test class's constructor.</remarks>
    internal static RouteTable Isolate(bool withTheProcess = false)
    {
        var table = new RouteTable(InFlow.Value);
        if (withTheProcess)
        {
            Process.CopyInto(table);
        }

        InFlow.Value = table;
        Interlocked.Increment(ref _flows);
        return table;
    }

    /// <summary>Ends an isolated table: the flow reads what it read before.</summary>
    public void Dispose()
    {
        if (!_isolated || Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        InFlow.Value = _previous;
        Interlocked.Decrement(ref _flows);
    }

    private void CopyInto(RouteTable table)
    {
        lock (_lock)
        {
            lock (table._lock)
            {
                table._manual.AddRange(_manual);
                table._groups.AddRange(_groups);
                table._defaultFallback = _defaultFallback;
                table.InvalidateCaches();
            }
        }
    }

    private readonly Lock _lock = new();

    // Registrations from direct Add() calls. Additive, exactly as before.
    private readonly List<RouteRegistration> _manual = new();

    // Registrations owned by a keyed contributor — one group per assembly's generated
    // __RaskRoutesRegistry, which passes its own typeof(...) as the key. Grouping is what makes
    // routes hot-reloadable: a refresh Replace()s just that assembly's set, so re-running it
    // neither duplicates its own routes (Add is AddRange) nor drops another assembly's, and never
    // touches _defaultFallback — which is seeded once by RaskDefaultFallback's [ModuleInitializer]
    // and could not be restored if a refresh cleared it.
    private readonly List<(object Key, RouteRegistration[] Items)> _groups = new();

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors |
                                DynamicallyAccessedMemberTypes.PublicProperties)]
    private Type? _defaultFallback;

    private IReadOnlyList<Route>? _treeCache;

    // Subset trees, keyed by the assembly asked about. Small and bounded: one entry per MOUNTED
    // application, which is one or two in practice. Cleared wherever _treeCache is, so a hot reload
    // or a Reset() invalidates every view of the table at once rather than leaving a stale subset
    // behind the fresh whole.
    private readonly Dictionary<Assembly, IReadOnlyList<Route>> _onlyCache = new();
    private readonly Dictionary<string, IReadOnlyList<Route>> _exceptCache =
        new(StringComparer.Ordinal);

    internal void Add(IEnumerable<RouteRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        lock (_lock)
        {
            _manual.AddRange(registrations);
            InvalidateCaches();
        }
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as the complete set owned by
    ///     <paramref name="groupKey" />, replacing any set previously registered under that key.
    ///     Generated per-assembly initializers call this (passing their own
    ///     <c>typeof(__RaskRoutesRegistry)</c>), so re-running one under hot reload swaps that
    ///     assembly's routes — picking up added, edited and deleted <c>[Route]</c> templates —
    ///     while leaving every other contributor, direct <see cref="Add" /> calls, and the
    ///     default fallback untouched.
    ///     <para>
    ///         The key is compared by reference and is never used for reflection, so it attracts
    ///         no trimmer analysis.
    ///     </para>
    /// </summary>
    internal void Replace(object groupKey, IEnumerable<RouteRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(registrations);

        var items = registrations as RouteRegistration[] ?? registrations.ToArray();
        lock (_lock)
        {
            for (var i = 0; i < _groups.Count; i++)
            {
                if (!ReferenceEquals(_groups[i].Key, groupKey))
                {
                    continue;
                }

                // An unrelated hot reload re-runs every RefreshAll(); skip the tree rebuild when
                // this contributor's routes are unchanged.
                if (_groups[i].Items.AsSpan().SequenceEqual(items))
                {
                    return;
                }

                _groups[i] = (groupKey, items);
                InvalidateCaches();
                return;
            }

            _groups.Add((groupKey, items));
            InvalidateCaches();
        }
    }

    internal void SetDefaultFallback(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors |
                                    DynamicallyAccessedMemberTypes.PublicProperties)]
        Type pageType)
    {
        ArgumentNullException.ThrowIfNull(pageType);
        lock (_lock)
        {
            _defaultFallback = pageType;
            InvalidateCaches();
        }
    }

    /// <summary>
    ///     The route table for a MOUNTED application: only the routes declared by
    ///     <paramref name="assembly" />.
    /// </summary>
    /// <remarks>
    ///     Registrations are already grouped per assembly — the generated <c>__RaskRoutesRegistry</c>
    ///     passes its own type as the group key, so that an assembly's routes can be swapped under hot
    ///     reload without touching another's. That grouping is what makes a mounted application possible:
    ///     the boundary between the console at <c>/_rask</c> and the app around it is which assembly
    ///     DECLARED a route, not which path it happens to start with.
    ///     <para>
    ///         Direct <see cref="Add" /> calls belong to the host application, not to a mounted one, so
    ///         they are excluded here and kept by <see cref="BuildTreeExcept(Assembly)" />.
    ///     </para>
    ///     <para>
    ///         The not-found fallback applies per subset: a mounted app that declares no catch-all falls
    ///         back to the framework's own page rather than inheriting the host application's
    ///         <c>[NotFound]</c>, which would otherwise render the host's markup inside the mounted app's
    ///         document.
    ///     </para>
    /// </remarks>
    internal IReadOnlyList<Route> BuildTree(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (_lock)
        {
            if (_onlyCache.TryGetValue(assembly, out var cached))
            {
                return cached;
            }

            var tree = BuildFrom(CollectGroups(assembly, only: true));
            _onlyCache[assembly] = tree;
            return tree;
        }
    }

    internal IReadOnlyList<Route> BuildTree()
    {
        lock (_lock)
        {
            if (_treeCache is not null)
            {
                return _treeCache;
            }

            _treeCache = BuildFrom(Flatten());
            return _treeCache;
        }
    }

    /// <summary>
    ///     The route table for the HOST application: everything except the routes declared by
    ///     <paramref name="assembly" />.
    /// </summary>
    /// <remarks>
    ///     The other half of <see cref="BuildTree(Assembly)" />. Without it a mounted application's pages
    ///     stay in the host's table too, so the host's root renders them inside its own document — which
    ///     is what "mounted" is supposed to stop.
    /// </remarks>
    internal IReadOnlyList<Route> BuildTreeExcept(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return BuildTreeExcept([assembly]);
    }

    /// <inheritdoc cref="BuildTreeExcept(Assembly)" />
    /// <remarks>
    ///     Rebuilt per call rather than captured by the host, because the table changes under hot reload —
    ///     a tree held across requests would keep serving routes that have since been edited away. The
    ///     cache is what makes that cheap, and it is cleared wherever the whole-tree cache is.
    /// </remarks>
    internal IReadOnlyList<Route> BuildTreeExcept(IReadOnlyList<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        return BuildTreeExcept(assemblies, RouteRegistry.ExceptKey(assemblies));
    }

    /// <summary><see cref="BuildTreeExcept(IReadOnlyList{Assembly})" /> with its key already computed by <see cref="RouteRegistry.ExceptKey" />.</summary>
    internal IReadOnlyList<Route> BuildTreeExcept(IReadOnlyList<Assembly> assemblies, string key)
    {
        if (assemblies.Count == 0)
        {
            return BuildTree();
        }

        lock (_lock)
        {
            if (_exceptCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var all = new List<RouteRegistration>(_manual);
            foreach (var group in _groups)
            {
                var owner = (group.Key as Type)?.Assembly;
                if (owner is null || (!assemblies.Any(a => ReferenceEquals(a, owner)) && !IsMountOnly(owner)))
                {
                    all.AddRange(group.Items);
                }
            }

            var tree = BuildFrom(all);
            _exceptCache[key] = tree;
            return tree;
        }
    }

    // Caller holds _lock. The group key is the generated __RaskRoutesRegistry type, so the assembly that
    // declared a route is recoverable from it. A key that is not a Type belongs to no assembly — a test
    // registering its own group — and is treated as the host's, which is the safe direction: a mounted
    // app gets only what it demonstrably declared.
    private List<RouteRegistration> CollectGroups(Assembly assembly, bool only)
    {
        var all = new List<RouteRegistration>();
        if (!only)
        {
            all.AddRange(_manual);
        }

        foreach (var group in _groups)
        {
            var owner = (group.Key as Type)?.Assembly;
            if (ReferenceEquals(owner, assembly) == only && (only || owner is null || !IsMountOnly(owner)))
            {
                all.AddRange(group.Items);
            }
        }

        return all;
    }

    // Caller holds _lock. The whole table and every subset are built here, fallback rule included, so a subset
    // behaves like a table in its own right rather than like a filtered view of somebody else's.
    private Route[] BuildFrom(List<RouteRegistration> effective)
    {
        // Inside the app's frame, as an app's own [NotFound, ParentRoute(typeof(Layout))] is: the menu stays in reach.
        if (!HasCatchAll(effective) && _defaultFallback is not null)
        {
            effective.Add(new RouteRegistration(_defaultFallback, RouteRegistry.DefaultFallbackTemplate, RootLayout(effective)));
        }

        var byParent = effective.ToLookup(r => r.Parent);

        Route Build(RouteRegistration r) =>
            new(r.PageType, r.Template, byParent[r.PageType].Select(Build).ToArray());

        return byParent[null].Select(Build).ToArray();
    }

    /// <summary>
    ///     Moves whenever the table changes, so what is read off it (PageBinder's segments) is read again — drawn from one
    ///     sequence for every table, so no two tables, nor two states of one, share a value.
    /// </summary>
    internal int Version { get; private set; } = Interlocked.Increment(ref _versions);

    /// <summary>
    ///     The names of the <c>{…}</c> segments a page is reached through — its own templates' and its
    ///     <c>[ParentRoute]</c> chain's — whatever its assembly: the properties of those names are filled from the path.
    /// </summary>
    internal HashSet<string> ParameterNamesOf(Type pageType)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        lock (_lock)
        {
            var all = new List<RouteRegistration>(_manual);
            foreach (var group in _groups)
            {
                all.AddRange(group.Items);
            }

            var seen = new HashSet<Type>();
            var pending = new Queue<Type>();
            pending.Enqueue(pageType);
            while (pending.TryDequeue(out var page))
            {
                if (!seen.Add(page))
                {
                    continue;
                }

                foreach (var registration in all.Where(r => r.PageType == page))
                {
                    if (!RouteRegistry.IsFallbackTemplate(registration.Template))
                    {
                        foreach (var segment in RoutePattern.Parse(registration.Template).Segments)
                        {
                            if (segment.Kind != SegmentKind.Literal)
                            {
                                names.Add(segment.ParamName);
                            }
                        }
                    }

                    if (registration.Parent is { } parent)
                    {
                        pending.Enqueue(parent);
                    }
                }
            }
        }

        return names;
    }

    // Caller holds _lock.
    private void InvalidateCaches()
    {
        Version = Interlocked.Increment(ref _versions);
        _treeCache = null;
        _onlyCache.Clear();
        _exceptCache.Clear();
    }

    /// <summary>
    ///     The local template registered for <paramref name="pageType" />, if any. A page's template lives in
    ///     its registration rather than in an attribute — <c>Page.Route</c> is read at compile time and baked
    ///     into the generated registry — so this is how the runtime recovers it without reflecting over the
    ///     type. The first registration wins, matching the generated <c>Routes.{Type}()</c> formatter for a
    ///     page that answers more than one template.
    /// </summary>
    internal bool TryGetLocalTemplate(Type pageType, out string template)
    {
        lock (_lock)
        {
            foreach (var r in Flatten())
            {
                if (r.PageType == pageType)
                {
                    template = r.Template;
                    return true;
                }
            }
        }

        template = string.Empty;
        return false;
    }

    internal void Reset()
    {
        lock (_lock)
        {
            _manual.Clear();
            _groups.Clear();
            _defaultFallback = null;
            InvalidateCaches();
        }
    }

    // Direct Add() registrations first, then each keyed group in the order it first registered.
    // Route matching sorts by specificity (RouteFlattener), not by this order, so the only thing
    // it decides is how equal-specificity ties fall — already unspecified. Caller holds _lock.
    private List<RouteRegistration> Flatten()
    {
        var total = _manual.Count;
        foreach (var group in _groups)
        {
            total += group.Items.Length;
        }

        var all = new List<RouteRegistration>(total + 1);
        all.AddRange(_manual);
        foreach (var group in _groups)
        {
            // The main tree: a mount-only assembly's pages are reachable through its mount alone.
            if ((group.Key as Type)?.Assembly is { } owner && IsMountOnly(owner))
            {
                continue;
            }

            all.AddRange(group.Items);
        }

        return all;
    }

    // An assembly that says its pages are served only where it is mounted ([assembly: MountOnlyRoutes]) is
    // left out of every tree but its own. Asked once per assembly, for every table: the answer is the assembly's and
    // cannot change, and the main tree is rebuilt on every hot reload.
    private static readonly ConcurrentDictionary<Assembly, bool> MountOnly = new();

    private static bool IsMountOnly(Assembly assembly) =>
        MountOnly.GetOrAdd(assembly, static a => a.IsDefined(typeof(MountOnlyRoutesAttribute), inherit: false));

    // The layout every page of the app is drawn in: the one route at "/" with no parent that other routes nest under.
    // Null when there is none — the built-in page then stands alone, as it always has — or when two would claim it.
    private static Type? RootLayout(List<RouteRegistration> registrations)
    {
        var parents = new HashSet<Type>();
        foreach (var registration in registrations)
        {
            if (registration.Parent is { } parent)
            {
                parents.Add(parent);
            }
        }

        Type? root = null;
        foreach (var registration in registrations)
        {
            if (registration.Parent is not null || registration.Template.Trim('/').Length != 0
                || registration.PageType == root || !parents.Contains(registration.PageType))
            {
                continue;
            }

            if (root is not null)
            {
                return null;
            }

            root = registration.PageType;
        }

        return root;
    }

    private static bool HasCatchAll(List<RouteRegistration> registrations)
    {
        // String check is sufficient: RoutePattern accepts both "{*name}" and "{**name}"
        // as catch-alls, and both contain the "{*" sequence. Literal segments that happen
        // to contain "{*" elsewhere aren't valid route templates.
        return registrations.Exists(r => r.Template.Contains("{*", StringComparison.Ordinal));
    }
}
