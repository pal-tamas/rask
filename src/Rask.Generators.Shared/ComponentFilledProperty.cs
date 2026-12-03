using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     A component property something other than the chain fills: the router binds a <c>[RouteParam]</c> or a
///     <c>[QueryParam]</c> from the URL, and a <c>[SkipFactory]</c> one is no chain step at all. Written without
///     <c>= null!</c> (RASK199): the chain treats a router-filled one as the optional step that line used to declare,
///     and RASKSUP004 answers its CS8618.
/// </summary>
internal static class ComponentFilledProperty
{
    private const string RouteParam = "Rask.Core.Routing.RouteParamAttribute";
    private const string QueryParam = "Rask.Core.Routing.QueryParamAttribute";
    private const string SkipFactory = "Rask.Core.SkipFactoryAttribute";

    /// <summary>Whether the router binds <paramref name="property" />, a non-nullable reference, from the URL.</summary>
    public static bool IsRouterFilled(IPropertySymbol property) =>
        IsNonNullableReference(property) && Has(property, RouteParam, QueryParam);

    /// <summary>Whether <paramref name="property" />, a non-nullable reference, is filled by the router or kept off the chain.</summary>
    public static bool IsFilled(IPropertySymbol property) =>
        IsNonNullableReference(property) && Has(property, RouteParam, QueryParam, SkipFactory);

    // An implied id is a record struct its error type cannot say it is (an error type answers IsReferenceType): a
    // `[RouteParam] VehicleId Id` holds no null for a `= null!` to stand for.
    private static bool IsNonNullableReference(IPropertySymbol property) =>
        property.Type is { IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } and not ITypeParameterSymbol &&
        !TypedIdShape.IsImplied(property.Type);

    private static bool Has(IPropertySymbol property, params string[] attributes) =>
        property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is { } name && attributes.Contains(name, System.StringComparer.Ordinal));
}
