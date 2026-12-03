using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     What a <c>public BelongsToTenant&lt;ProductCategory&gt;? Category { get; private set; }</c> declares on a shared aggregate:
///     the aggregate it names, and the column of the sharing table each tenant's value is kept in (<c>CategoryId</c>, of the
///     category's key type, nullable).
/// </summary>
/// <remarks>
///     Shared as source because the column is no member of the aggregate: the registration, the read face and the form model
///     each reconstruct it from here.
/// </remarks>
internal static class BelongsToTenantShape
{
    /// <summary>The metadata name of <c>Rask.Data.BelongsToTenant&lt;TAggregate&gt;</c>.</summary>
    public const string MetadataName = "Rask.Data.BelongsToTenant`1";

    /// <summary>The aggregate <paramref name="type" /> refers to — <c>ProductCategory</c> of <c>BelongsToTenant&lt;ProductCategory&gt;?</c> — or null.</summary>
    public static INamedTypeSymbol? TargetOf(ITypeSymbol type) =>
        Reference(type) is { } named && named.TypeArguments[0] is INamedTypeSymbol target ? target : null;

    /// <summary><c>BelongsToTenant&lt;T&gt;</c> itself, whether <paramref name="type" /> is it or its nullable form; null for another type.</summary>
    public static INamedTypeSymbol? Reference(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type is INamedTypeSymbol { Name: "BelongsToTenant", TypeArguments.Length: 1 } named &&
               string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal)
            ? named
            : null;
    }

    /// <summary>Whether <paramref name="property" /> is a <c>BelongsToTenant</c> reference.</summary>
    public static bool Is(IPropertySymbol property) => !property.IsStatic && TargetOf(property.Type) is not null;

    /// <summary>The sharing table's column <paramref name="property" /> is kept in: <c>CategoryId</c>.</summary>
    public static string KeyName(IPropertySymbol property) => property.Name + BelongsToShape.KeySuffix;

    /// <summary>The key type of the aggregate <paramref name="property" /> names, or null when it names no entity.</summary>
    public static ITypeSymbol? KeyTypeOf(IPropertySymbol property) =>
        TargetOf(property.Type) is { } target && AggregateShape.TryGetIdType(target, out var key) ? key : null;

    /// <summary>Every <c>BelongsToTenant</c> <paramref name="entity" /> declares, its bases' included up to Rask's own.</summary>
    public static IEnumerable<IPropertySymbol> Of(INamedTypeSymbol entity)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var type = entity; type is not null && !IsRaskDataType(type); type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(p => seen.Add(p.Name) && Is(p)))
            {
                yield return property;
            }
        }
    }

    /// <summary>Whether <paramref name="entity" /> says <c>ISharedBy&lt;TTenant&gt;</c>: whether its rows have a sharing row.</summary>
    public static bool IsShared(INamedTypeSymbol entity) =>
        entity.AllInterfaces.Any(static i => i is { Name: "ISharedBy", TypeArguments.Length: 1 } && IsRaskDataType(i));

    /// <summary>Why <paramref name="property" /> cannot be mapped, one sentence each — none when it can (RASK224).</summary>
    /// <param name="property">The declared reference.</param>
    /// <param name="declaration">Its declaring syntax.</param>
    public static List<string> ProblemsOf(IPropertySymbol property, PropertyDeclarationSyntax declaration)
    {
        var problems = new List<string>();
        var entity = property.ContainingType;
        var target = TargetOf(property.Type)!;

        if (declaration.Modifiers.Any(static m => string.Equals(m.ValueText, "partial", StringComparison.Ordinal)))
        {
            problems.Add($"it is partial, and a reference is a plain property: declare 'public {BelongsToShape.Display(property)} {property.Name} {{ get; private set; }}'");
        }
        else if (property.SetMethod is null || property.SetMethod.IsInitOnly)
        {
            problems.Add("it has no setter, which each tenant's value is written back through: declare '{ get; private set; }'");
        }

        if (property.IsStatic)
        {
            problems.Add("it is static, and a reference is a row's");
        }

        if (property.Type is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
        {
            problems.Add($"it is not nullable, and a tenant that does not use the row has none: declare 'BelongsToTenant<{target.Name}>?'");
        }

        if (!AggregateShape.IsAggregate(entity) || !AggregateShape.IsMappedEntity(entity))
        {
            problems.Add($"'{entity.Name}' is no aggregate, and each tenant's value is kept on a shared aggregate's sharing row");
        }
        else if (!IsShared(entity))
        {
            problems.Add($"'{entity.Name}' is not shared by the tenants, so it has no sharing row to keep each tenant's value on: " +
                         $"declare it ': ISharedBy<Tenant>', or make the reference a 'BelongsTo<{target.Name}>?'");
        }
        else if (entity.IsGenericType || !IsNameable(entity))
        {
            problems.Add($"'{entity.Name}' is {(entity.IsGenericType ? "generic" : "nested in a type Rask's generated code cannot see")}, so Rask cannot write the reference back");
        }

        if (!AggregateShape.IsAggregate(target) || !AggregateShape.IsMappedEntity(target))
        {
            problems.Add(AggregateShape.IsEntity(target)
                ? $"'{target.Name}' is a child of another aggregate — refer to its root"
                : $"'{target.Name}' is no aggregate");
        }
        else if (target.AllInterfaces.Any(static i => string.Equals(i.Name, "ITenant", StringComparison.Ordinal) && IsRaskDataType(i)))
        {
            problems.Add($"'{target.Name}' is the tenant, which the sharing row names already");
        }

        if (HasMember(entity, KeyName(property)))
        {
            problems.Add($"'{entity.Name}' already has a '{KeyName(property)}', the name the read face gives the tenant's value — rename one");
        }

        return problems;
    }

    private static bool HasMember(INamedTypeSymbol entity, string name)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (!type.GetMembers(name).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNameable(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRaskDataType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
}
