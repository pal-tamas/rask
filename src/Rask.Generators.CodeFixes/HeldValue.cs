using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.CodeFixes;

/// <summary>The one value a value object declared from a Rask.Values base holds, and how code reads it.</summary>
internal static class HeldValue
{
    /// <summary>
    ///     How the value is read, the first way that gives <paramref name="target" />: <c>Value</c>, a moment's
    ///     <c>Utc</c> or <c>Utc.UtcDateTime</c>, the one member of a record declared straight from <c>Value</c>.
    /// </summary>
    /// <param name="type">The value object, nullable or not.</param>
    /// <param name="optional">Whether it may be null, and so is read with <c>?.</c>.</param>
    /// <param name="target">What takes the value.</param>
    /// <param name="compilation">The compilation both are of.</param>
    /// <returns>The members to read, or null for a type that holds no one value, a password or a secret, or a value that does not go there.</returns>
    public static string? ReadAs(ITypeSymbol? type, bool optional, ITypeSymbol target, Compilation compilation) =>
        Reads(type)
            .Where(read => compilation.ClassifyCommonConversion(optional ? Optional(read.Held, compilation) : read.Held, target).IsImplicit)
            .Select(static read => read.Member)
            .FirstOrDefault();

    // A password or a secret is shown masked and written nowhere by accident: whoever means to read one writes it themselves.
    private static IEnumerable<(ITypeSymbol Held, string Member)> Reads(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol declared)
        {
            return [];
        }

        for (var current = declared; current is not null; current = current.BaseType)
        {
            if (!IsRaskValue(current))
            {
                continue;
            }

            switch (current.Name)
            {
                case "Text" or "Number" or "Day" when Property(current, "Value") is { } value:
                    return [(value.Type, value.Name)];
                case "Integer" when Property(declared, "Value") is { } whole:
                    return [(whole.Type, whole.Name)];
                case "Moment" when Property(current, "Utc") is { } utc && Property(utc.Type, "UtcDateTime") is { } instant:
                    return [(utc.Type, utc.Name), (instant.Type, utc.Name + "." + instant.Name)];
                case "Value" when OnlyMember(declared) is { } only:
                    return [(only.Type, only.Name)];
                case "Password" or "Secret":
                    return [];
            }
        }

        return [];
    }

    // `record PackageKind(Package Value) : Value`: the one positional member, whatever it is called.
    private static IPropertySymbol? OnlyMember(INamedTypeSymbol type) =>
        type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 1 && !SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, type)) is { } made &&
        !type.InstanceConstructors.Any(static c => c.Parameters.Length > 1)
            ? Property(type, made.Parameters[0].Name)
            : null;

    private static IPropertySymbol? Property(ITypeSymbol type, string name) =>
        type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => p is { IsStatic: false, DeclaredAccessibility: Accessibility.Public });

    private static ITypeSymbol Optional(ITypeSymbol held, Compilation compilation) =>
        held.IsValueType && held.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T
            ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(held)
            : held;

    private static bool IsRaskValue(INamedTypeSymbol type) =>
        type is { ContainingType: null, Arity: 0 } && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal);
}
