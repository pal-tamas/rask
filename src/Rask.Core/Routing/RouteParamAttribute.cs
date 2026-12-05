namespace Rask.Core.Routing;

/// <summary>
///     Fills this property from the <c>{…}</c> path segment <paramref name="name" /> names, for the rare page whose
///     segment and property are called differently. A segment named as its property needs nothing:
///     <c>[Route("/drivers/{Id}")]</c> fills <c>public required DriverId Id { get; init; }</c> by itself.
/// </summary>
/// <remarks>
///     The property's type is what the segment must be: a <see cref="string" />, an enum, a typed id or any
///     <see cref="IParsable{TSelf}" />. An address whose segment is not one is not the page's — it falls to the next
///     route or to the not-found page. RASK008 reports a name no segment has; RASK242 one that only repeats the
///     property's own name.
///     <para>
///         A route parameter is user input, whatever its declared type: a <c>DriverId</c> proves the segment is an
///         id, never that it is one this visitor may see. Authorize on the way to the data, not on the shape of the URL.
///     </para>
/// </remarks>
/// <param name="name">The template segment to read.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RouteParamAttribute(string name) : Attribute
{
    /// <summary>The template segment to read.</summary>
    public string Name { get; } = name;
}
