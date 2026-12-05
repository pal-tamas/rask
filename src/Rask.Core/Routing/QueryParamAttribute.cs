namespace Rask.Core.Routing;

/// <summary>
///     Fills this property from the page address's query string, under the property's name in camelCase —
///     <c>[QueryParam] public SortDirection Dir { get; set; }</c> reads <c>?dir=descending</c>.
/// </summary>
/// <remarks>
///     Only a property that says so is filled from the address: a page's other public properties (a form's
///     <c>Password</c>) are never settable from a link. Give <paramref name="name" /> only when the key differs from
///     the camelCase name — RASK242 reports one that repeats it. A value the property cannot hold (an unknown enum
///     word from an old bookmark, <c>?page=abc</c>) is read as if the key were not there: the property keeps its
///     initializer.
/// </remarks>
/// <param name="name">The query key, when it is not the property's name in camelCase.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class QueryParamAttribute(string? name = null) : Attribute
{
    /// <summary>The query key, or <see langword="null" /> for the property's name in camelCase.</summary>
    public string? Name { get; } = name;
}
