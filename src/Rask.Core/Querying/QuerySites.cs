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
    private static readonly ConcurrentDictionary<(Type Component, string Member), QuerySite?> ByMember = new();
    private static readonly ConcurrentDictionary<System.Reflection.Module, byte> Initialized = new();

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
        var site = new QuerySite(reads, key);
        Sites[(component, member, line)] = site;

        // A member's one query is found by the member alone, whatever line the compiler names for a call spread over
        // several; a member with two is told apart by the line only.
        ByMember.AddOrUpdate((component, member), site, static (_, _) => null);
    }

    internal static QuerySite Find(Type component, string member, int line)
    {
        // The component's module describes its sites in its initializer: run it, in case nothing has touched the
        // module yet in a way that runs it (a browser host need not).
        if (Initialized.TryAdd(component.Module, 0))
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(component.Module.ModuleHandle);
        }

#pragma warning disable
        if (OperatingSystem.IsBrowser())
        {
            System.Console.Out.WriteLine($"[qdbg] find {component.FullName}.{member}:{line} asm={component.Assembly.GetName().Name} sites={Sites.Count} [{string.Join(",", Sites.Keys.Select(k => k.Component.Name + "." + k.Member + ":" + k.Line))}] types={string.Join(",", component.Assembly.GetTypes().Where(t => t.Name.Contains("Queries")).Select(t => t.FullName))}");
        }
#pragma warning restore
        if (Sites.TryGetValue((component, member, line), out var site))
        {
            return site;
        }

        return ByMember.TryGetValue((component, member), out var only) && only is not null ? only : QuerySite.Unknown;
    }
}
