using System.Collections.Concurrent;
using System.ComponentModel;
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
        Sites[(component, member, line)] = new QuerySite(reads, key);
    }

    internal static QuerySite Find(Type component, string member, int line) =>
        Sites.TryGetValue((component, member, line), out var site) ? site : QuerySite.Unknown;
}
