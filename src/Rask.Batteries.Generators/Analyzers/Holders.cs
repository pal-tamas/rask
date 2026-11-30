using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The types of one compilation whose members EF Core materializes and whose factories set them: its aggregates and
///     entities, its classes derived from <c>Rask.Data.ValueObject</c>, and the plain classes an entity holds as a
///     complex type (at any depth, as <see cref="AggregateShape.MaxValueObjectDepth" /> allows).
/// </summary>
/// <remarks>
///     Records are never holders — a positional record's constructor sets every member. The complex types are found by
///     walking the compilation's own entities once, on first ask; build it once per compilation.
/// </remarks>
internal sealed class Holders(Compilation compilation)
{
    private const string ValueObjectBase = "ValueObject";
    private const string RaskData = "Rask.Data";

    private readonly Lazy<HashSet<INamedTypeSymbol>> _held = new(() => HeldClasses(compilation));

    /// <summary>Whether <paramref name="type" /> is a holder.</summary>
    public bool Contains(INamedTypeSymbol type) =>
        type is { TypeKind: TypeKind.Class, IsRecord: false } &&
        (AggregateShape.IsEntity(type) || IsValueObjectClass(type) || _held.Value.Contains(type.OriginalDefinition));

    /// <summary>Whether <paramref name="type" /> derives, at any depth, from <c>Rask.Data.ValueObject</c>.</summary>
    public static bool IsValueObjectClass(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: ValueObjectBase, Arity: 0, ContainingType: null } &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<INamedTypeSymbol> HeldClasses(Compilation compilation)
    {
        var held = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var entity in Types(compilation.Assembly.GlobalNamespace).Where(static t => AggregateShape.IsEntity(t)))
        {
            Walk(entity, held, 0);
        }

        return held;
    }

    // The plain classes `owner` holds as complex types, and theirs in turn.
    private static void Walk(INamedTypeSymbol owner, HashSet<INamedTypeSymbol> held, int depth)
    {
        if (depth >= AggregateShape.MaxValueObjectDepth)
        {
            return;
        }

        foreach (var property in owner.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.Type is INamedTypeSymbol { TypeKind: TypeKind.Class, IsRecord: false } type &&
                type.Locations.Any(static l => l.IsInSource) &&
                AggregateShape.IsValueObjectType(type) &&
                held.Add(type.OriginalDefinition))
            {
                Walk(type, held, depth + 1);
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol root)
    {
        foreach (var member in root.GetMembers())
        {
            if (member is INamespaceSymbol inner)
            {
                foreach (var type in Types(inner))
                {
                    yield return type;
                }
            }
            else if (member is INamedTypeSymbol type)
            {
                foreach (var nested in Nested(type))
                {
                    yield return nested;
                }
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type) =>
        new[] { type }.Concat(type.GetTypeMembers().SelectMany(Nested));
}
