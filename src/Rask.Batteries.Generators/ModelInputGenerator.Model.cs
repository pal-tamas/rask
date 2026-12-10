using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

public sealed partial class ModelInputGenerator
{
    private static Entity? GetEntity(GeneratorSyntaxContext ctx, CancellationToken cancellationToken)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        // The same entities the registry maps — see ModelRegistryGenerator.GetCandidate for why abstract, static and
        // generic classes are not ones. A nested one has no namespace to put its writes beside it in, and a row keyed
        // by several columns is written through the aggregate that holds it.
        if (!GeneratedModelShape.IsCandidate(symbol) || symbol.ContainingType is not null ||
            CompositeKeyShape.HasCompositeKey(symbol))
        {
            return null;
        }

        var shape = GeneratedModelShape.Describe(symbol, cancellationToken);
        var child = GeneratedModelShape.IsChildEntity(symbol);

        return new Entity(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            symbol.Name,
            symbol.ContainingNamespace.IsGlobalNamespace ? "" : symbol.ContainingNamespace.ToDisplayString(),
            symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            shape.IdType?.ToDisplayString(TypeFormat),
            shape.Versioned,
            AggregateShape.IsDeletable(symbol),
            child,
            SymbolLocation.From(symbol),
            new EquatableArray<string>(AggregateReferencesOf(symbol)),
            new EquatableArray<StaleRule>(HeldValueObjects(shape).SelectMany(StaleRulesOf).Distinct()),
            new EquatableArray<UniqueKey>(child ? Enumerable.Empty<UniqueKey>() : UniqueKeysOf(symbol, ctx.SemanticModel.Compilation, cancellationToken)));
    }

    // The value objects the aggregate holds, and the ones they hold in turn.
    private static IEnumerable<ModelValueObject> HeldValueObjects(ModelShape shape) =>
        shape.Members.Select(static m => m.ValueObject)
            .Concat(shape.ValueObjects.SelectMany(static v => v.Members.Select(static m => m.ValueObject)))
            .OfType<ModelValueObject>()
            .Distinct();

    /// <summary>
    ///     The properties that reach another AGGREGATE — one of them, or a collection of them. This is what
    ///     RASK087 refuses, and it is the whole write-side border: an aggregate may hold another's id and
    ///     nothing else.
    /// </summary>
    /// <remarks>
    ///     Each entry is <c>property|target|idType|kind</c>, where kind is <c>one</c> or <c>many</c> — the two
    ///     want different fixes, on opposite sides of the relationship — and the id type is what the
    ///     replacement property would be declared as.
    /// </remarks>
    private static IEnumerable<string> AggregateReferencesOf(INamedTypeSymbol symbol)
    {
        foreach (var property in GeneratedModelShape.Properties(symbol))
        {
            if (property.IsStatic || property.IsIndexer ||
                property.DeclaredAccessibility != Accessibility.Public ||
                property.GetMethod is not { DeclaredAccessibility: Accessibility.Public })
            {
                continue;
            }

            // A HasMany of another aggregate is RASK319's (AggregateBoundaryAnalyzer).
            if (property.Type is INamedTypeSymbol { Name: "HasMany", TypeArguments.Length: 1 } part &&
                string.Equals(part.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
            {
                continue;
            }

            // One of them: a navigation EF would map, which is the traversal the border exists to stop.
            if (property.Type is INamedTypeSymbol single && AggregateShape.IsAggregate(single))
            {
                yield return Reference(property.Name, single, "one");
                continue;
            }

            foreach (var contract in property.Type.AllInterfaces.Concat(
                         property.Type is INamedTypeSymbol named ? [named] : Array.Empty<INamedTypeSymbol>()))
            {
                if (contract.ConstructedFrom.SpecialType != SpecialType.System_Collections_Generic_IEnumerable_T ||
                    contract.TypeArguments[0] is not INamedTypeSymbol element ||
                    !AggregateShape.IsAggregate(element))
                {
                    continue;
                }

                yield return Reference(property.Name, element, "many");
                break;
            }
        }

        static string Reference(string property, INamedTypeSymbol target, string kind) =>
            property + "|" + target.Name + "|"
            + (AggregateShape.TryGetIdType(target, out var id) && id is not null
                ? id.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
                : "Guid")
            + "|" + kind;
    }
}
