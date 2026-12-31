using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Core.Components;

/// <summary>
///     The built-in 404 page, rendered when no route matches — inside the app's root layout (the route at <c>/</c> its
///     pages nest under), so the menu stays in reach. With the UI kit on it is <c>Ui.NotFound</c>. Replace it by
///     declaring your own <c>[NotFound]</c> page rather than editing this.
/// </summary>
[DrawnOnce]
public sealed class DefaultNotFoundPage : Component
{
    // Cached at mount because LiveRenderContext.Current is null during disposal, so
    // Unmount can't re-resolve RouteState from the render scope.
    private RouteState? _route;

    protected override Task OnMount()
    {
        // Re-render when the route changes so the displayed missing-path stays accurate
        // for in-session navigations into other unknown routes.
        _route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
        if (_route is null)
        {
            return Task.CompletedTask;
        }

        _route.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        if (_route is null)
        {
            return Task.CompletedTask;
        }

        _route.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    // Stands where the path goes while the sentence is read from the catalog. No address holds it.
    private const string PathPlace = "\u0001";

    // The tab says what the page says. The last title in the walk wins, so this one stands over the app's.
    protected override Component? HeadAssets => Title[RaskStrings.Get(RaskString.NotFoundTitle, "Page not found")];

    // What the app's frame shows of it — the last breadcrumb, the heading of a header bar — when its layout reads the title.
    protected override string? PageTitle => RaskStrings.Get(RaskString.NotFoundTitle, "Page not found");

    // It names no colour: the page's own text on the page's own ground, light or dark, with a kit or none.
    protected override Component? Render()
    {
        // The kit's callout where the host has the kit on: one sentence and the way home, inside the app's frame.
        if (RaskDocumentDefaults.Current?.NotFound is { } kit)
        {
            return kit();
        }

        var route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
        return Div
            .Style("max-width:640px;margin:4rem auto;padding:0 1rem;font-family:system-ui,sans-serif;")[
            H1.Style("margin:0 0 0.75rem;font-size:2rem;")[
                RaskStrings.Get(RaskString.NotFoundTitle, "Page not found")],
            P.Style("margin:0 0 1.25rem;line-height:1.5;")[Said(route)],
            A
                .Href("/")
                .Style("display:inline-block;padding:0.5rem 0.9rem;border:1px solid;color:inherit;text-decoration:none;border-radius:0.375rem;")
                [RaskStrings.Get(RaskString.NotFoundBackHome, "Back to home")]
        ];
    }

    // A page that found nothing has a route, and its address holds the key it looked for, which no sentence repeats.
    private static Component[] Said(RouteState? route)
    {
        if (route is { IsMissing: true })
        {
            return [RaskStrings.Get(RaskString.PageNotFound, "The page you requested could not be found.")];
        }

        return Sentence(route?.Path is { Length: > 0 } path ? path : "/");
    }

    // The sentence around the path, which is what the visitor typed: written as text, never as markup, and
    // never as part of the text the sentence is formatted from. A translation from before the sentence
    // carried the path has no place for it, and gets it where it always stood: after the text.
    private static Component[] Sentence(string path)
    {
        var shown = Code.Style("background:color-mix(in srgb,currentColor 10%,transparent);padding:0.1rem 0.35rem;border-radius:0.25rem;")[path];
        var sentence = RaskStrings.Get(RaskString.NotFoundBody, "No route is registered for {0}.", PathPlace);
        var at = sentence.IndexOf(PathPlace, StringComparison.Ordinal);

        return at < 0 ? [sentence, shown, "."] : [sentence[..at], shown, sentence[(at + PathPlace.Length)..]];
    }
}
