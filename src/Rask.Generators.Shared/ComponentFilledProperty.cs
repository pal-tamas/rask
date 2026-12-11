using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     A component property something other than the chain fills: the router binds a path segment (<c>{Id}</c> or
///     <c>[RouteParam("x")]</c>) or a <c>[QueryParam]</c> from the URL, and a <c>[SkipFactory]</c> one is no chain step at all. Written without
///     <c>= null!</c> (RASK199): the chain treats a router-filled one as the optional step that line used to declare,
///     and RASKSUP004 answers its CS8618. A <c>[QueryParam]</c> of a value type with no initializer is optional too: absent
///     means its type's default.
/// </summary>
internal static class ComponentFilledProperty
{
    private const string RouteParam = "Rask.Core.Routing.RouteParamAttribute";
    private const string QueryParam = "Rask.Core.Routing.QueryParamAttribute";
    private const string SkipFactory = "Rask.Core.SkipFactoryAttribute";
    private const string Route = "Rask.Core.Routing.RouteAttribute";

    /// <summary>Whether the router binds <paramref name="property" />, a non-nullable reference, from the URL.</summary>
    public static bool IsRouterFilled(IPropertySymbol property) =>
        IsNonNullableReference(property) && (Has(property, RouteParam, QueryParam) || IsSegment(property));

    /// <summary>
    ///     Whether <paramref name="property" /> is a settable, non-nullable <c>[QueryParam]</c> the app did not mark
    ///     <c>required</c>, of any type: an absent query parameter is the property's initializer, or its type's default, so
    ///     it is never a required step. A nullable one is optional already; an <c>init</c> one is no step at all — the
    ///     factory cannot assign it again.
    /// </summary>
    public static bool IsOptionalQueryParam(IPropertySymbol property) =>
        !property.IsRequired && property.SetMethod is { IsInitOnly: false } &&
        property.Type.NullableAnnotation != NullableAnnotation.Annotated &&
        property.Type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T &&
        Has(property, QueryParam);

    /// <summary>Whether <paramref name="property" />, a non-nullable reference, is filled by the router or kept off the chain.</summary>
    public static bool IsFilled(IPropertySymbol property) =>
        IsNonNullableReference(property) && (Has(property, RouteParam, QueryParam, SkipFactory) || IsSegment(property));

    // An implied id is a record struct its error type cannot say it is (an error type answers IsReferenceType): a
    // `[RouteParam] VehicleId Id` holds no null for a `= null!` to stand for.
    private static bool IsNonNullableReference(IPropertySymbol property) =>
        property.Type is { IsReferenceType: true, NullableAnnotation: not NullableAnnotation.Annotated } and not ITypeParameterSymbol &&
        !TypedIdShape.IsImplied(property.Type);

    // `{Slug}` in the page's [Route] fills `Slug` with no attribute on it.
    private static bool IsSegment(IPropertySymbol property) =>
        property.ContainingType.GetAttributes().Any(a =>
            string.Equals(a.AttributeClass?.ToDisplayString(), Route, System.StringComparison.Ordinal)
            && a.ConstructorArguments.Length > 0 && a.ConstructorArguments[0].Value is string template
            && (template.IndexOf("{" + property.Name + "}", System.StringComparison.OrdinalIgnoreCase) >= 0
                || template.IndexOf("{" + property.Name + "?}", System.StringComparison.OrdinalIgnoreCase) >= 0));

    private static bool Has(IPropertySymbol property, params string[] attributes) =>
        property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is { } name && attributes.Contains(name, System.StringComparer.Ordinal));
}
