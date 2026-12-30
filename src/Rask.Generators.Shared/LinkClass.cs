using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>A class whose rows say which rows of one entity another refers to, and nothing else.</summary>
internal static class LinkClass
{
    /// <summary>
    ///     What <paramref name="link" />, held in a list by <paramref name="owner" />, refers to — the entity of its one
    ///     <c>BelongsTo&lt;Lamp&gt;</c>, or the other half of its <c>Entity&lt;(Mast, Lamp)&gt;</c> key — or null when it says more, or
    ///     something else.
    /// </summary>
    public static INamedTypeSymbol? TargetOf(INamedTypeSymbol owner, INamedTypeSymbol link)
    {
        if (link.TypeKind != TypeKind.Class || link.IsAbstract || link.Interfaces.Any(static i => !IsGenerated(i)) || IdOf(link) is not { } id)
        {
            return null;
        }

        var written = link.GetMembers().Where(static m => m is { IsStatic: false, IsImplicitlyDeclared: false } && !IsGenerated(m)).ToList();
        if (written.Exists(static m => m is IFieldSymbol or IEventSymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary } or INamedTypeSymbol))
        {
            return null;
        }

        var properties = written.OfType<IPropertySymbol>().ToList();
        if (id is INamedTypeSymbol { IsTupleType: true, TupleElements.Length: 2 } pair)
        {
            return properties.Count == 0 ? Other(owner, pair) : null;
        }

        var references = properties.Where(static p => ReferredBy(p) is not null).ToList();
        var target = references.Where(p => !Same(ReferredBy(p), owner)).ToList();
        var back = properties.Where(p => Same(ReferredBy(p), owner) || Same(p.Type, IdOf(owner))).ToList();
        return target.Count == 1 && back.Count <= 1 && properties.Count == target.Count + back.Count ? ReferredBy(target[0]) : null;
    }

    /// <summary>The key type of an entity: the argument of its <c>Entity&lt;TId&gt;</c>, or of the <c>Aggregate&lt;TId&gt;</c> over it.</summary>
    public static ITypeSymbol? IdOf(INamedTypeSymbol entity)
    {
        for (var type = entity.BaseType; type is not null; type = type.BaseType)
        {
            if (type is { Name: "Entity", Arity: 1, ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } })
            {
                return type.TypeArguments[0];
            }
        }

        return null;
    }

    /// <summary>What a required <c>BelongsTo&lt;X&gt;</c> property refers to; null for any other property.</summary>
    public static INamedTypeSymbol? ReferredBy(IPropertySymbol property) =>
        property.Type is INamedTypeSymbol { Name: "BelongsTo", Arity: 1, ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } } reference
            ? reference.TypeArguments[0] as INamedTypeSymbol
            : null;

    private static INamedTypeSymbol? Other(INamedTypeSymbol owner, INamedTypeSymbol pair)
    {
        var (first, second) = (pair.TupleElements[0].Type, pair.TupleElements[1].Type);
        return (Same(first, owner), Same(second, owner)) switch
        {
            (true, false) => second as INamedTypeSymbol,
            (false, true) => first as INamedTypeSymbol,
            _ => null,
        };
    }

    private static bool Same(ITypeSymbol? one, ITypeSymbol? other) => one is not null && SymbolEqualityComparer.Default.Equals(one, other);

    // What Rask's own generators add to the class beside what is written in it.
    private static bool IsGenerated(ISymbol symbol) =>
        symbol.DeclaringSyntaxReferences.Length > 0 &&
        symbol.DeclaringSyntaxReferences.All(static r => r.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));
}
