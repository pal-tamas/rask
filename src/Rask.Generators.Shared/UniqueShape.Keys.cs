using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

internal static partial class UniqueShape
{
    /// <summary>
    ///     What makes a property of <paramref name="type" /> unique, or null: a value object that says <c>Unique&lt;…&gt;</c> of
    ///     itself, scoped by the marker's arguments and filtered by its <c>UniqueWhen&lt;TEntity&gt;.When</c>.
    /// </summary>
    public static UniqueUse? UseOf(ITypeSymbol type)
    {
        var value = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        if (value is not INamedTypeSymbol named || MarkerOf(named) is not { } marker)
        {
            return null;
        }

        return new UniqueUse(named, [.. marker.TypeArguments], WhenOf(named));
    }

    /// <summary>The <c>Unique</c> a value object says of itself — the generic one when it says one — or null.</summary>
    public static INamedTypeSymbol? MarkerOf(INamedTypeSymbol type)
    {
        INamedTypeSymbol? found = null;
        foreach (var contract in type.AllInterfaces)
        {
            if (string.Equals(contract.Name, "Unique", StringComparison.Ordinal) && IsRaskValues(contract) &&
                (found is null || contract.Arity > found.Arity))
            {
                found = contract;
            }
        }

        return found;
    }

    /// <summary>Whether <paramref name="type" /> says <c>UniqueRefused</c>: the app's own sentence for a clash, its static <c>Refused</c>.</summary>
    public static bool SaysRefused(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static i => i is { Name: "UniqueRefused", Arity: 0 } && IsRaskValues(i));

    /// <summary>
    ///     The read face the <c>UniqueRefused&lt;THolder&gt;</c> <paramref name="type" /> says takes — the row its sentence
    ///     names — or null. Another generator's read face is an error type here, known by its name.
    /// </summary>
    public static ITypeSymbol? RefusedHolderOf(INamedTypeSymbol type) =>
        type.AllInterfaces.FirstOrDefault(static i => i is { Name: "UniqueRefused", Arity: 1 } && IsRaskValues(i))?.TypeArguments[0];

    /// <summary>
    ///     Whether <paramref name="holder" /> is <paramref name="entity" />'s read face — <c>CompanyRead</c> beside
    ///     <c>Company</c> — by name, as a generator that does not see the face yet knows it.
    /// </summary>
    public static bool IsReadFaceOf(ITypeSymbol holder, INamedTypeSymbol entity) =>
        string.Equals(holder.Name, ReadFaceName.Of(entity), StringComparison.Ordinal) &&
        (holder.TypeKind == TypeKind.Error ||
         string.Equals(holder.ContainingNamespace?.ToDisplayString(), entity.ContainingNamespace?.ToDisplayString(), StringComparison.Ordinal));

    /// <summary>The entity of the <c>UniqueWhen&lt;TEntity&gt;</c> <paramref name="type" /> says, or null.</summary>
    public static INamedTypeSymbol? WhenOf(INamedTypeSymbol type) =>
        type.AllInterfaces.FirstOrDefault(static i => i is { Name: "UniqueWhen", Arity: 1 } && IsRaskValues(i))?.TypeArguments[0] as INamedTypeSymbol;

    /// <summary>
    ///     Whether a unique value of <paramref name="value" /> is one column: a value object of one value (a typed id
    ///     among them, a moment aside), or a plain value — a number, a text, an enum, a <c>Guid</c>.
    /// </summary>
    public static bool StoredAsOneColumn(ITypeSymbol value) =>
        (value is INamedTypeSymbol named && AggregateShape.IsValueObjectType(named) && AggregateShape.HoldsOneValue(named) &&
         !string.Equals(AggregateShape.DeclaredValueBaseOf(named), "Moment", StringComparison.Ordinal)) ||
        value.SpecialType != SpecialType.None || value.TypeKind == TypeKind.Enum ||
        (value.ContainingNamespace?.ToDisplayString() is "System" && value.IsValueType);

    /// <summary>What a type argument after the value means for the key.</summary>
    public static UniquePart PartOf(INamedTypeSymbol entity, ITypeSymbol argument)
    {
        if (argument is not INamedTypeSymbol named)
        {
            return new UniquePart(UniquePartKind.Unknown, null);
        }

        if (IsTenant(entity, named) ||
            (!AggregateShape.IsAggregate(entity) && AggregateShape.IsEntity(named) && KeysTo(entity, named).Count == 0))
        {
            // A child keeps its root's tenant: an aggregate it neither belongs to nor refers to is that tenant.
            return new UniquePart(UniquePartKind.Tenant, named);
        }

        return AggregateShape.IsEntity(named) ? new UniquePart(UniquePartKind.Aggregate, named) : new UniquePart(UniquePartKind.Unknown, null);
    }

    /// <summary>
    ///     The members of <paramref name="entity" /> that name a row of <paramref name="aggregate" />: its references to it
    ///     (<c>BelongsTo&lt;Provider&gt;</c>), the parent holding it in a collection, else a property named for it (<c>ProviderId</c>).
    /// </summary>
    public static List<string> KeysTo(INamedTypeSymbol entity, INamedTypeSymbol aggregate)
    {
        var references = BelongsToShape.Of(entity)
            .Where(p => SymbolEqualityComparer.Default.Equals(BelongsToShape.TargetOf(p.Type), aggregate))
            .Select(static p => p.Name)
            .ToList();

        var parents = GeneratedModelShape.Properties(aggregate)
            .Select(p => GeneratedModelShape.DescribeChild(aggregate, p))
            .Where(c => c is not null && SymbolEqualityComparer.Default.Equals(c.ChildType, entity))
            .Select(static c => c!.Name);

        var keys = references.Concat(parents).ToList();
        if (keys.Count == 0 && GeneratedModelShape.Properties(entity).Any(p => string.Equals(p.Name, aggregate.Name + "Id", StringComparison.Ordinal)))
        {
            keys.Add(aggregate.Name + "Id");
        }

        return keys;
    }

    // The tenant: the type the entity's IBelongsTo<TTenant> names, or any ITenant.
    private static bool IsTenant(INamedTypeSymbol entity, INamedTypeSymbol argument) =>
        SymbolEqualityComparer.Default.Equals(AggregateShape.TenantOf(entity), argument) ||
        argument.AllInterfaces.Any(static i =>
            i is { Name: "ITenant", Arity: 0 } &&
            string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal));
}

