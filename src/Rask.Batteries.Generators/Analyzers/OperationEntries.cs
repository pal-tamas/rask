using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The operation entries the generator wrote for an aggregate: the static extension members of
///     <c>SupplyOperations</c>, told by their <c>[GeneratedCode("Rask.Operations")]</c>.
/// </summary>
internal static class OperationEntries
{
    /// <summary>Whether <paramref name="method" /> is a generated operation entry.</summary>
    internal static bool IsEntry(IMethodSymbol method) =>
        method.GetAttributes().Any(static a =>
            a.AttributeClass is { Name: "GeneratedCodeAttribute" } &&
            a.ConstructorArguments.Length > 0 &&
            string.Equals(a.ConstructorArguments[0].Value as string, OperationGenerator.Tool, StringComparison.Ordinal));

    /// <summary>The generated entries of <paramref name="aggregate" /> named <paramref name="name" />.</summary>
    internal static IEnumerable<IMethodSymbol> Named(INamedTypeSymbol aggregate, string name) =>
        aggregate.ContainingNamespace
            .GetTypeMembers(aggregate.Name + "Operations")
            .SelectMany(static holder => holder.GetMembers().OfType<INamedTypeSymbol>())
            .Where(static block => block.IsExtension)
            .SelectMany(block => block.GetMembers(name).OfType<IMethodSymbol>())
            .Where(static method => method.IsStatic && IsEntry(method));

    /// <summary>The aggregate a generated entry is an extension of, or null for any other method.</summary>
    internal static INamedTypeSymbol? AggregateOf(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol extended } && IsEntry(method)
            ? extended
            : null;
}
