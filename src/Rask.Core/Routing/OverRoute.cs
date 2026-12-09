namespace Rask.Core.Routing;

/// <summary>
///     Provided around a page drawn over its list (<see cref="OverAttribute{TList}" />): the kit's dialog the page draws
///     opens by itself and closes back to the list's address, and a submit its form hands an entry does the same.
/// </summary>
/// <param name="Page">The page over the list.</param>
internal sealed record OverRoute(Type Page)
{
    /// <summary>Back to the list's address, the query kept.</summary>
    internal void Close() => OverRoutes.Close(Rendered);
}
