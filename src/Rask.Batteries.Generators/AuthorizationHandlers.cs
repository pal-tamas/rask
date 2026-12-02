using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators;

/// <summary>What the app's authorization handlers are written for: the requirement Rask registers a policy of.</summary>
internal static class AuthorizationHandlers
{
    private const string Handler = "Microsoft.AspNetCore.Authorization.AuthorizationHandler";

    /// <summary>
    ///     The requirement <paramref name="type" /> handles when it is a handler Rask can register — concrete, not generic,
    ///     deriving from <c>AuthorizationHandler&lt;TRequirement&gt;</c> or <c>AuthorizationHandler&lt;TRequirement,
    ///     TResource&gt;</c> — or null.
    /// </summary>
    public static INamedTypeSymbol? RequirementOf(INamedTypeSymbol type)
    {
        if (type is not { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } ||
            type.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
        {
            return null;
        }

        for (var at = type.BaseType; at is not null; at = at.BaseType)
        {
            if (at is { IsGenericType: true, TypeArguments.Length: 1 or 2 } &&
                string.Equals(at.ConstructedFrom.ContainingNamespace.ToDisplayString() + "." + at.Name, Handler, StringComparison.Ordinal))
            {
                return at.TypeArguments[0] as INamedTypeSymbol;
            }
        }

        return null;
    }

    /// <summary>Whether a policy can make <paramref name="requirement" /> itself: <c>new TRequirement()</c>.</summary>
    public static bool IsMadeBare(INamedTypeSymbol requirement) =>
        requirement is { IsAbstract: false, IsGenericType: false, TypeKind: TypeKind.Class } &&
        requirement.InstanceConstructors.Any(static c =>
            c.Parameters.Length == 0 && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal);
}
