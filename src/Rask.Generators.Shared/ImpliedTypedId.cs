using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     Where an id nobody declared lives: TypedIdGenerator writes <c>VehicleId</c> into the namespace of the entity that
///     names it as its key (<c>Vehicle : Aggregate&lt;VehicleId&gt;</c>), and every other generator, which sees only
///     the unresolved name, asks here for its full one.
/// </summary>
internal static class ImpliedTypedId
{
    // One walk of the compilation's own types per compilation, however many generators and members ask.
    private static readonly ConditionalWeakTable<Compilation, Dictionary<string, string?>> Namespaces = new();

    /// <summary>
    ///     The fully qualified name of the implied id <paramref name="type" /> — <c>global::Fleet.VehicleId</c> — or null
    ///     when it is not one, or two entities in different namespaces name one of its name.
    /// </summary>
    public static string? FqnOf(ITypeSymbol type, Compilation compilation)
    {
        if (!TypedIdShape.IsImplied(type) ||
            !Namespaces.GetValue(compilation, Walk).TryGetValue(type.Name, out var ns) ||
            ns is null)
        {
            return null;
        }

        return ns.Length == 0 ? "global::" + type.Name : "global::" + ns + "." + type.Name;
    }

    /// <summary>
    ///     The namespace an implied id of <paramref name="entity" /> is written into, with its name — or null when the
    ///     entity's key is not an implied id, or the entity only inherits it.
    /// </summary>
    /// <remarks>
    ///     Only the class whose own base list writes the name (<c>Aggregate&lt;VehicleId&gt;</c>,
    ///     <c>AuditedAggregate&lt;VehicleId&gt;</c>) places it: a <c>Vehicle : VehicleBase</c> in another namespace
    ///     inherits that id, it does not get a second one.
    /// </remarks>
    public static (string Namespace, string Name)? Of(INamedTypeSymbol entity)
    {
        if (!AggregateShape.TryGetIdType(entity, out var id) || !TypedIdShape.IsImplied(id) || id is null ||
            entity.BaseType is not { } direct ||
            !direct.TypeArguments.Any(argument => argument.TypeKind == TypeKind.Error && string.Equals(argument.Name, id.Name, StringComparison.Ordinal)))
        {
            return null;
        }

        var ns = entity.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : "";
        return (ns, id.Name);
    }

    // Name -> namespace ("" for the global one), or null where two namespaces each get an id of that name.
    private static Dictionary<string, string?> Walk(Compilation compilation)
    {
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        var pending = new Stack<INamespaceOrTypeSymbol>();
        pending.Push(compilation.SourceModule.GlobalNamespace);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current is INamespaceSymbol ns)
            {
                foreach (var inner in ns.GetNamespaceMembers())
                {
                    pending.Push(inner);
                }
            }
            else if (current is INamedTypeSymbol { TypeKind: TypeKind.Class } type && Of(type) is { } id)
            {
                found[id.Name] = found.TryGetValue(id.Name, out var seen) && !string.Equals(seen, id.Namespace, StringComparison.Ordinal)
                    ? null
                    : id.Namespace;
            }

            foreach (var member in current.GetTypeMembers())
            {
                pending.Push(member);
            }
        }

        return found;
    }
}
