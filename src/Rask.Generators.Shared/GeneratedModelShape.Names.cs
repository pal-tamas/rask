using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     The names of the types another Rask generator makes — a read face, an implied id — which every other generator sees
///     unresolved and writes from here, apart from the model's description so a generator that only names types links
///     this alone.
/// </summary>
internal static partial class GeneratedModelShape
{
    /// <summary>The display format generated code names types in: fully qualified, keeping <c>?</c>.</summary>
    public static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    ///     The entity whose generated read face <paramref name="type" /> is — an unresolved <c>ProductRead</c> —
    ///     the only mapped entity of that name in the compilation (in the namespace it was qualified with); null when it
    ///     is not one.
    /// </summary>
    public static INamedTypeSymbol? ReadEntityFor(ITypeSymbol type, Compilation compilation)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Error, Arity: 0, ContainingType: null } named ||
            named.Name.Length <= ReadFaceName.Suffix.Length ||
            !named.Name.EndsWith(ReadFaceName.Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var qualifier = named.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : null;
        var stem = named.Name.Substring(0, named.Name.Length - ReadFaceName.Suffix.Length);

        // A nested entity's face carries its parents' names in front, so the entity's own name ends the stem.
        var found = compilation
            .GetSymbolsWithName(name => stem.EndsWith(name, StringComparison.Ordinal), SymbolFilter.Type)
            .OfType<INamedTypeSymbol>()
            .Where(candidate => AggregateShape.IsMappedEntity(candidate)
                                && string.Equals(ReadFaceName.Of(candidate), named.Name, StringComparison.Ordinal)
                                && (qualifier is null || string.Equals(
                                    candidate.ContainingNamespace is { IsGlobalNamespace: false } cns ? cns.ToDisplayString() : null,
                                    qualifier,
                                    StringComparison.Ordinal)))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Take(2)
            .ToList();
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>
    ///     The full name of the type another Rask generator makes that the unresolved <paramref name="type" /> names —
    ///     a read face, or an id nobody declared — or null when it names none.
    /// </summary>
    public static string? GeneratedFqn(ITypeSymbol type, Compilation compilation)
    {
        if (type.TypeKind != TypeKind.Error)
        {
            return null;
        }

        return ReadEntityFor(type, compilation) is { } read ? ReadFaceName.Fqn(read) : ImpliedTypedId.FqnOf(type, compilation);
    }

    /// <summary>
    ///     <paramref name="type" /> displayed in <paramref name="format" />, with every unresolved type another Rask
    ///     generator makes inside it — <c>ProductRead</c>, <c>List&lt;ProductRead&gt;</c> — written as its fully
    ///     qualified name.
    /// </summary>
    /// <remarks>
    ///     An error type displays as the bare name its author wrote, and a bare name emitted into generated
    ///     code in another namespace does not bind. A type that mentions no generated type is displayed
    ///     exactly as before, so no existing generated output changes.
    /// </remarks>
    public static string DisplayName(ITypeSymbol type, SymbolDisplayFormat format, Compilation? compilation) =>
        compilation is null || !MentionsUnresolvedModel(type, compilation)
            ? type.ToDisplayString(format)
            : Rebuild(type, format, compilation);

    // A read face is a class, so an unresolved `ProductRead?` is displayed as the nullable reference it is.
    private static ITypeSymbol? NullableUnresolvedGenerated(ITypeSymbol type, Compilation compilation) =>
        (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } nullable &&
         ReadEntityFor(nullable.TypeArguments[0], compilation) is not null
            ? nullable.TypeArguments[0]
            : null);

    private static bool MentionsUnresolvedModel(ITypeSymbol type, Compilation compilation) =>
        type switch
        {
            IArrayTypeSymbol array => MentionsUnresolvedModel(array.ElementType, compilation),
            INamedTypeSymbol { TypeKind: TypeKind.Error } error when GeneratedFqn(error, compilation) is not null => true,
            INamedTypeSymbol named => named.TypeArguments.Any(t => MentionsUnresolvedModel(t, compilation)),
            _ => false,
        };

    private static string Rebuild(ITypeSymbol type, SymbolDisplayFormat format, Compilation compilation)
    {
        var annotated = (format.MiscellaneousOptions & SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier) != SymbolDisplayMiscellaneousOptions.None
                        && type.NullableAnnotation == NullableAnnotation.Annotated
                        && !type.IsValueType
                ? "?"
                : "";

        switch (type)
        {
            case IArrayTypeSymbol array:
                return Rebuild(array.ElementType, format, compilation) + "[" + new string(',', array.Rank - 1) + "]" + annotated;

            // An implied id is a struct the error type cannot say it is: its `?` is Nullable<T>'s, shown in every format.
            case INamedTypeSymbol { TypeKind: TypeKind.Error } error when GeneratedFqn(error, compilation) is { } generated:
                return generated + (TypedIdShape.IsImplied(error) && error.NullableAnnotation == NullableAnnotation.Annotated ? "?" : annotated);

            // `VehicleId?` over an implied id: the compiler may bind it as Nullable<T> of the error type, which displays
            // as Nullable`1<…>; it is the struct's `?`.
            case INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } lifted
                when TypedIdShape.IsImplied(lifted.TypeArguments[0]):
                return Rebuild(lifted.TypeArguments[0].WithNullableAnnotation(NullableAnnotation.NotAnnotated), format, compilation) + "?";

            // Displayed as the nullable reference it is, not as Nullable<T> around a class.
            case INamedTypeSymbol nullable when NullableUnresolvedGenerated(nullable, compilation) is { } inner:
                return Rebuild(inner, format, compilation) +
                       ((format.MiscellaneousOptions & SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier) != SymbolDisplayMiscellaneousOptions.None ? "?" : "");

            case INamedTypeSymbol { TypeArguments.Length: > 0 } generic when MentionsUnresolvedModel(generic, compilation):
                var definition = generic.ToDisplayString(format
                    .WithGenericsOptions(SymbolDisplayGenericsOptions.None)
                    .RemoveMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
                return definition + "<" +
                       string.Join(", ", generic.TypeArguments.Select(t => Rebuild(t, format, compilation))) +
                       ">" + annotated;

            default:
                return type.ToDisplayString(format);
        }
    }
}
