namespace Rask.Core.Routing;

/// <summary>
///     Provided around a list while a page is open over it (<see cref="OverAttribute{TList}" />): a link the list writes to itself, its next page
///     or another sort, is the list's address and not the one of the page over it.
/// </summary>
/// <param name="Over">The page over the list.</param>
internal sealed record ListRoute(Type Over)
{
    /// <summary>The list's path, where <paramref name="route" /> stands at the page over it.</summary>
    internal string PathIn(RouteState route) => OverRoutes.ListPath(Over, route.RoutePath);
}
