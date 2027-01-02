using System.Security.Claims;
using Rask.Core.Globalization;
using QueryCollection = Rask.Core.Routing.QueryCollection;

namespace Rask.Server.Prerender;

/// <summary>What a page is rendered for.</summary>
/// <param name="Path">The route path, with any <c>PathBase</c> already removed.</param>
/// <param name="Query">The query the page sees through <c>RouteState</c>.</param>
/// <param name="User">The principal the page renders for.</param>
/// <param name="Culture">The negotiated culture, or <c>null</c> when the app configured no languages.</param>
/// <param name="Chain">The resolved route chain, outermost layout first.</param>
/// <param name="NotFoundPage">The not-found page the path fell through to, or <c>null</c>.</param>
/// <param name="Forbidden">The page of the chain the user may not open, drawn as the forbidden sentence, or <c>null</c>.</param>
/// <param name="ForPrint">
///     Rendered for a printer: nothing finishes what the render leaves out, so <see cref="PageRenderResult.Unsettled" />
///     reports it (see <c>LiveSession.RenderInitialRootAsync</c>).
/// </param>
/// <param name="IsFollowed">A browser opens the page and hears what comes after the answer, so the answer needn't hold everything.</param>
/// <param name="ForPost">Rendered for a form that was posted: what its forms hold is read with them (<see cref="PageRenderResult.Forms" />).</param>
internal readonly record struct PageRenderInput(
    string Path,
    QueryCollection Query,
    ClaimsPrincipal User,
    CultureNegotiation? Culture,
    IReadOnlyList<Type> Chain,
    Type? NotFoundPage,
    Type? Forbidden = null,
    bool ForPrint = false,
    bool IsFollowed = false,
    bool ForPost = false);
