using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     What a <c>public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }</c> declares: the aggregate it names (or the
///     child of another aggregate), the column it is mapped to (<c>VehicleId</c>, of the vehicle's key type) and whether
///     that column is required.
/// </summary>
/// <remarks>
///     Shared as source because the column is no member of the entity: the read face, the form model and the analyzers each
///     reconstruct it from here.
/// </remarks>
internal static class BelongsToShape
{
    /// <summary>The metadata name of <c>Rask.Data.BelongsTo&lt;TTarget&gt;</c>.</summary>
    public const string MetadataName = "Rask.Data.BelongsTo`1";

    /// <summary>The suffix of the column's name: <c>Vehicle</c> → <c>VehicleId</c>.</summary>
    public const string KeySuffix = "Id";

    /// <summary>The end of the name of the file a reference's registration is generated into: <c>Shop.Contract.BelongsTo.g.cs</c>.</summary>
    public const string GeneratedFileSuffix = ".BelongsTo.g.cs";

    /// <summary>The aggregate (or child of one) <paramref name="type" /> refers to — <c>Vehicle</c> of <c>BelongsTo&lt;Vehicle&gt;?</c> — or null for another type.</summary>
    public static INamedTypeSymbol? TargetOf(ITypeSymbol type) =>
        Reference(type) is { } named && named.TypeArguments[0] is INamedTypeSymbol target ? target : null;

    /// <summary><c>BelongsTo&lt;Vehicle&gt;</c> itself, whether <paramref name="type" /> is it or its nullable form; null for another type.</summary>
    public static INamedTypeSymbol? Reference(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type is INamedTypeSymbol { Name: "BelongsTo", TypeArguments.Length: 1 } named &&
               string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal)
            ? named
            : null;
    }

    /// <summary>
    ///     Whether <paramref name="property" /> is a <c>BelongsTo</c> reference — one the row holds or one its getter computes:
    ///     both are mapped to the column <c>{Name}Id</c> and read the same way.
    /// </summary>
    public static bool Is(IPropertySymbol property) => !property.IsStatic && TargetOf(property.Type) is not null;

    /// <summary>
    ///     Whether <paramref name="property" /> is a computed reference — <c>public BelongsTo&lt;Pistol&gt; Pistol =&gt;
    ///     ModifiedPistol ?? OriginalPistol;</c>: an expression-bodied getter, with no setter, which the database computes as a
    ///     stored column. A getter with a block body is none: it stays RASK194's.
    /// </summary>
    public static bool IsComputed(IPropertySymbol property) =>
        Is(property) && property is { SetMethod: null, IsAbstract: false } &&
        property.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>().FirstOrDefault() is { } declaration &&
        ComputedBodyOf(declaration) is not null;

    /// <summary>The column <paramref name="property" /> is mapped to: <c>VehicleId</c>.</summary>
    public static string KeyName(IPropertySymbol property) => property.Name + KeySuffix;

    /// <summary>Whether the reference is optional — <c>BelongsTo&lt;Vehicle&gt;?</c> — which makes its column nullable.</summary>
    public static bool IsOptional(IPropertySymbol property) =>
        property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    /// <summary>The key type of the entity <paramref name="property" /> names, or null when it names no entity.</summary>
    public static ITypeSymbol? KeyTypeOf(IPropertySymbol property) =>
        TargetOf(property.Type) is { } target && AggregateShape.TryGetIdType(target, out var key) ? key : null;

    /// <summary>
    ///     Every <c>BelongsTo</c> <paramref name="entity" /> declares, its bases' included up to Rask's own, derived first.
    /// </summary>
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

    /// <summary>
    ///     Why <paramref name="property" /> cannot be mapped, one sentence each — none when it can.
    /// </summary>
    /// <param name="property">The declared reference.</param>
    /// <param name="declaration">Its declaring syntax.</param>
    public static List<string> ProblemsOf(IPropertySymbol property, PropertyDeclarationSyntax declaration)
    {
        var problems = new List<string>();
        var entity = property.ContainingType;
        var target = TargetOf(property.Type)!;

        // A computed reference has no setter by design: its body is RASK295's to read.
        var computed = IsComputed(property);
        if (!computed && declaration.Modifiers.Any(static m => string.Equals(m.ValueText, "partial", StringComparison.Ordinal)))
        {
            problems.Add($"it is partial, and a reference is a plain property: declare 'public {Display(property)} {property.Name} {{ get; private set; }}'");
        }
        else if (!computed && (property.SetMethod is { IsInitOnly: true } || (property.SetMethod is null && !IsGetOnlyAuto(declaration))))
        {
            problems.Add("it has no setter and no field of its own, which the row's id is written back through: declare '{ get; private set; }', or '{ get; }' when only its constructors set it");
        }

        if (property.IsStatic)
        {
            problems.Add("it is static, and a reference is a row's");
        }

        if (!AggregateShape.IsEntity(entity))
        {
            problems.Add($"'{entity.Name}' is no entity, so it has no row to keep the id in");
        }
        else if (entity.IsGenericType || !IsNameable(entity))
        {
            problems.Add($"'{entity.Name}' is {(entity.IsGenericType ? "generic" : "nested in a type Rask's generated code cannot see")}, so Rask cannot write the reference back");
        }

        // An aggregate, or a child of another one: a row with a table and a key of its own to point at.
        if (!AggregateShape.IsMappedEntity(target))
        {
            problems.Add($"'{target.Name}' is no entity: refer to an aggregate, or to a child of another aggregate");
        }
        else if (!string.Equals(property.Name, AggregateShape.TenantMember, StringComparison.Ordinal) && AggregateShape.IsTenantAggregate(target))
        {
            problems.Add($"'{target.Name}' is the tenant, which the table's 'Tenant' says: name it 'Tenant' — 'public BelongsTo<{target.Name}> Tenant {{ get; }}'");
        }
        else if (string.Equals(property.Name, AggregateShape.TenantMember, StringComparison.Ordinal) && AggregateShape.IsTenantAggregate(target) &&
                 property.SetMethod is not null)
        {
            // Rask stamps the tenant from the one in flight on insert and refuses a row moved to another; a setter would
            // let the row's own code write some other tenant into it.
            problems.Add($"Rask writes the row's tenant, so nothing else may: declare it get-only — 'public {Display(property)} Tenant {{ get; }}'");
        }
        else if (HoldsAsChild(target, entity))
        {
            problems.Add($"'{entity.Name}' is a child of '{target.Name}', which reaches it already");
        }
        else if (!AggregateShape.IsAggregate(target) && HoldsAsChild(entity, target))
        {
            problems.Add($"'{target.Name}' is a child of '{entity.Name}' itself, which holds it already");
        }

        if (HasMember(entity, KeyName(property)))
        {
            problems.Add($"'{entity.Name}' already has a '{KeyName(property)}' — remove it: the BelongsTo is mapped to that column");
        }

        return problems;
    }

    /// <summary>
    ///     Whether the reference is <c>{ get; }</c>: an auto-property its constructors set, written back through the compiler's
    ///     backing field rather than a setter.
    /// </summary>
    public static bool IsGetOnlyAuto(PropertyDeclarationSyntax declaration) =>
        declaration is { ExpressionBody: null, AccessorList.Accessors: { Count: 1 } accessors } &&
        accessors[0] is { Body: null, ExpressionBody: null } getter &&
        getter.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GetAccessorDeclaration);

    /// <summary>
    ///     The body of an expression-bodied getter — <c>=&gt; ModifiedPistol ?? OriginalPistol</c>, or <c>{ get =&gt; … }</c> — or
    ///     null when the declaration has none.
    /// </summary>
    public static ExpressionSyntax? ComputedBodyOf(PropertyDeclarationSyntax declaration) =>
        declaration.ExpressionBody?.Expression ??
        (declaration.AccessorList?.Accessors is { Count: 1 } accessors &&
         accessors[0].IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GetAccessorDeclaration)
            ? accessors[0].ExpressionBody?.Expression
            : null);

    /// <summary>The type as the declaration spells it, for a message: <c>BelongsTo&lt;Vehicle&gt;?</c>.</summary>
    public static string Display(IPropertySymbol property) =>
        property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat
            .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));

    /// <summary>
    ///     Whether <paramref name="holder" /> holds <paramref name="held" /> in a collection of children, which reaches it
    ///     already: the read face's way back. Never an aggregate, which no collection holds as a child.
    /// </summary>
    /// <param name="holder">The entity that may hold the other.</param>
    /// <param name="held">The entity that may be held.</param>
    /// <returns>Whether <paramref name="held" /> is one of <paramref name="holder" />'s children.</returns>
    public static bool HoldsAsChild(INamedTypeSymbol holder, INamedTypeSymbol held) =>
        GeneratedModelShape.Properties(holder).Any(p =>
            GeneratedModelShape.DescribeChild(holder, p) is { } child &&
            SymbolEqualityComparer.Default.Equals(child.ChildType, held));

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

    // A file-local class at the namespace's level names the entity: every type around it is reachable from there.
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
