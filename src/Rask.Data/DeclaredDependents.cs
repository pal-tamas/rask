using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The <c>HasMany&lt;T&gt;</c> of other aggregates generated code declared, by the aggregate holding them — and the binding
///     of each such property to the aggregate it is on, as that aggregate is made.
/// </summary>
internal static class DeclaredDependents
{
    private static readonly ConcurrentDictionary<Type, ConcurrentQueue<IDependents>> Declared = new();

    // Each aggregate type's dependents, its bases' included: what an aggregate being made looks up.
    private static readonly ConcurrentDictionary<Type, IDependents[]> ByType = new();

    // Read as every aggregate is made: a process that declares none pays one field read.
    private static volatile bool _any;

    /// <summary>Whether any aggregate declares dependents.</summary>
    public static bool Any => _any;

    /// <summary>Records one declaration.</summary>
    public static void Declare(IDependents dependents)
    {
        Declared.GetOrAdd(dependents.Parent, static _ => new ConcurrentQueue<IDependents>()).Enqueue(dependents);
        ByType.Clear();
        _any = true;
    }

    /// <summary>The dependents <paramref name="aggregate" /> declares, its bases' included.</summary>
    public static IDependents[] Of(Type aggregate) =>
        _any ? ByType.GetOrAdd(aggregate, static type => Collect(type)) : [];

    /// <summary>
    ///     Whether the rows of <paramref name="entity" /> that <paramref name="column" /> points at <paramref name="parent" /> by are
    ///     its dependents — deleted by the parent's delete itself, so no row of them holds it back.
    /// </summary>
    public static bool IsBack(Type parent, Type entity, string column) =>
        _any && Array.Exists(Of(parent), d => d.IsBack(entity, column));

    /// <summary>Whether <paramref name="key" /> is the reference by which dependents name the parent holding them.</summary>
    public static bool IsBackKey(IReadOnlyForeignKey key) =>
        _any && key.Properties is [var only] && IsBack(key.PrincipalEntityType.ClrType, key.DeclaringEntityType.ClrType, only.Name);

    /// <summary>
    ///     Every aggregate type the delete of <paramref name="parent" /> deletes through its dependents' cascade: its
    ///     dependents, theirs, and so on — what the pages showing them hear of when it goes.
    /// </summary>
    public static IEnumerable<Type> Cascaded(Type parent)
    {
        HashSet<Type> seen = [];
        Stack<Type> next = new([parent]);
        while (next.TryPop(out var type))
        {
            foreach (var dependents in Of(type).Where(d => seen.Add(d.Dependent)))
            {
                next.Push(dependents.Dependent);
                yield return dependents.Dependent;
            }
        }
    }

    /// <summary>Points each <c>HasMany</c> of dependents <paramref name="aggregate" /> declares at the rows that name it.</summary>
    public static void Bind(object aggregate)
    {
        if (!_any)
        {
            return;
        }

        foreach (var dependents in Of(aggregate.GetType()))
        {
            dependents.Bind(aggregate);
        }
    }

    private static IDependents[] Collect(Type aggregate)
    {
        List<IDependents> all = [];
        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            if (Declared.TryGetValue(type, out var declared))
            {
                all.AddRange(declared);
            }
        }

        return [.. all];
    }
}
