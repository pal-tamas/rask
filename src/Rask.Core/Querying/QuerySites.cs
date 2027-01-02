using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     The <c>Query(…)</c> call sites of an app's components, as its generated code describes them: what each reads,
///     and the component state it reads it under. Machinery — an app writes <c>Query(() =&gt; …)</c>.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class QuerySites
{
    private static readonly ConcurrentDictionary<(Type Component, string Member, int Line), QuerySite> Sites = new();
    private static readonly ConcurrentDictionary<(Type Component, string Member), QuerySite?> ByMember = new();
    private static readonly ConcurrentDictionary<Type, (string[] Paging, string[] Others)[]> Paged = new();

    /// <summary>Describes the call site on <paramref name="line" /> of <paramref name="member" /> of <paramref name="component" />.</summary>
    /// <param name="component">The component type.</param>
    /// <param name="member">The member the call is in, as <c>[CallerMemberName]</c> names it.</param>
    /// <param name="line">The call's line, as <c>[CallerLineNumber]</c> gives it.</param>
    /// <param name="reads">The aggregates the lambda reads; null when they are not known.</param>
    /// <param name="key">The values the lambda reads off the component; null when it reads none.</param>
    public static void Add(Type component, string member, int line, Type[]? reads, Func<Component, object?[]>? key)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(member);
        Register(component, member, line, new QuerySite(reads, key));
    }

    /// <summary>
    ///     Describes a call site whose read the generator proved depends on the tenant alone — it reads nothing off the
    ///     component and nothing about the user — so its result is shared by every open session of the same tenant.
    /// </summary>
    /// <param name="component">The component type.</param>
    /// <param name="member">The member the call is in, as <c>[CallerMemberName]</c> names it.</param>
    /// <param name="line">The call's line, as <c>[CallerLineNumber]</c> gives it.</param>
    /// <param name="reads">The aggregates the lambda reads.</param>
    public static void AddShared(Type component, string member, int line, Type[] reads)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(reads);
        Register(component, member, line, QuerySite.SharedBy(reads));
    }

    /// <summary>Describes a query that reads one page of its rows, and what else of the address it reads them under.</summary>
    /// <param name="component">The component type.</param>
    /// <param name="paging">The <c>[QueryParam]</c> members that say which page: what <c>Paginate</c> or <c>Skip</c> is handed.</param>
    /// <param name="others">The other <c>[QueryParam]</c> members it reads: one that moves takes the paging back to its first page.</param>
    public static void AddPaged(Type component, string[] paging, string[] others)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(paging);
        ArgumentNullException.ThrowIfNull(others);
        Paged.AddOrUpdate(component, [(paging, others)], (_, known) => [.. known, (paging, others)]);
    }

    /// <summary>The rows a query holds, of a type the generated code cannot name.</summary>
    /// <param name="query">The query, as its component's member hands it.</param>
    /// <returns>What it read; null before the first read lands.</returns>
    public static object? RowsOf(object? query) => (query as ILiveQuery)?.Drawn;

    /// <summary>What <paramref name="member" /> of <paramref name="holder" /> holds, a component's state of a type the generated code cannot name.</summary>
    /// <param name="holder">The object; null for none.</param>
    /// <param name="member">A public property of it.</param>
    /// <returns>Its value; null where there is no holder.</returns>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The generated code that calls it keeps the type's public properties by a DynamicDependency.")]
    public static object? MemberOf(object? holder, string member) => holder?.GetType().GetProperty(member)?.GetValue(holder);

    /// <summary>
    ///     The paging members of <paramref name="component" /> that start over once <paramref name="written" /> have moved: a list
    ///     read under something else is another list. One written with them stays as it was written.
    /// </summary>
    internal static HashSet<string> StartOver(Type component, HashSet<string> written) =>
        Paged.TryGetValue(component, out var queries)
            ? queries.Where(query => query.Others.Any(written.Contains)).SelectMany(static query => query.Paging)
                .Where(member => !written.Contains(member)).ToHashSet(StringComparer.Ordinal)
            : new(StringComparer.Ordinal);

    private static void Register(Type component, string member, int line, QuerySite site)
    {
        Sites[(component, member, line)] = site;

        // A member's one query is found by the member alone, whatever line the compiler names for a call spread over
        // several; a member with two is told apart by the line only.
        ByMember.AddOrUpdate((component, member), site, static (_, _) => null);
    }

    internal static QuerySite Find(Type component, string member, int line)
    {
        if (Sites.TryGetValue((component, member, line), out var site))
        {
            return site;
        }

        return ByMember.TryGetValue((component, member), out var only) && only is not null ? only : QuerySite.Unknown;
    }
}
