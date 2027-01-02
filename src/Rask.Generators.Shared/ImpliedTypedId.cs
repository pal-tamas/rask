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
    private static readonly ConditionalWeakTable<Compilation, Implied> Namespaces = new();

    /// <summary>
    ///     The fully qualified name of the implied id <paramref name="type" /> — <c>global::Fleet.VehicleId</c> — or null
    ///     when it is not one, or two entities in different namespaces name one of its name.
    /// </summary>
    /// <remarks>
    ///     A name written qualified (<c>Fleet.VehicleId</c>, or bare through an app's
    ///     <c>global using VehicleId = Fleet.VehicleId;</c>) is the id of that namespace, whichever others exist.
    /// </remarks>
    public static string? FqnOf(ITypeSymbol type, Compilation compilation)
    {
        if (!TypedIdShape.IsImplied(type))
        {
            return null;
        }

        var implied = Namespaces.GetValue(compilation, Walk);
        if (WrittenNamespace(type) is { } written)
        {
            var full = written + "." + type.Name;
            return implied.FullNames.Contains(full) ? "global::" + full : null;
        }

        if (!implied.ByName.TryGetValue(type.Name, out var ns) || ns is null)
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
    ///     inherits that id, it does not get a second one. A name written qualified — through an app's own
    ///     <c>global using VehicleId = Fleet.VehicleId;</c>, say — places it in the namespace it names instead.
    /// </remarks>
    public static (string Namespace, string Name)? Of(INamedTypeSymbol entity)
    {
        if (!AggregateShape.TryGetIdType(entity, out var id) || !TypedIdShape.IsImplied(id) || id is null ||
            entity.BaseType is not { } direct ||
            !direct.TypeArguments.Any(argument => argument.TypeKind == TypeKind.Error && string.Equals(argument.Name, id.Name, StringComparison.Ordinal)))
        {
            return null;
        }

        var ns = WrittenNamespace(id) ??
                 (entity.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : "");
        return (ns, id.Name);
    }

    // The namespace a qualified name wrote (`Fleet.VehicleId` → Fleet), which the unresolved type keeps; null for a bare one.
    private static string? WrittenNamespace(ITypeSymbol id) =>
        id.ContainingNamespace is { IsGlobalNamespace: false } written ? written.ToDisplayString() : null;

    // Name -> namespace ("" for the global one), or null where two namespaces each get an id of that name; and every
    // id's full name, for a name written qualified.
    private static Implied Walk(Compilation compilation)
    {
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        var full = new HashSet<string>(StringComparer.Ordinal);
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
                full.Add(id.Namespace.Length == 0 ? id.Name : id.Namespace + "." + id.Name);
            }

            foreach (var member in current.GetTypeMembers())
            {
                pending.Push(member);
            }
        }

        return new Implied(found, full);
    }

    private sealed class Implied(IReadOnlyDictionary<string, string?> byName, ISet<string> fullNames)
    {
        public IReadOnlyDictionary<string, string?> ByName { get; } = byName;

        public ISet<string> FullNames { get; } = fullNames;
    }
}
