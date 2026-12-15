using Microsoft.Extensions.Primitives;
using Rask.Core.Routing;
using Rask.Site.Tests.Infrastructure;
using Navigator = Rask.Core.Routing.Navigator;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

// GoQueryDemo is the query widget the Routing guide hosts. It reads RouteState for the live readout and
// changes the current URL's query with Go. The mutation tests run Go inside a handler over the internal
// Navigator (page-independent); the render tests mount the demo over a stub RouteState.
public sealed partial class GoQueryDemoTests : ComponentTest
{
    [Fact]
    public void An_empty_query_shows_the_empty_placeholder()
    {
        var routeState = new RouteState { Path = "/guides/routing" };

        var html = new LiveHost(() => GoQueryDemo, TestServices.Default(routeState: routeState))
            .RenderAsLiveRoot();

        Assert.Contains("(empty)", html);
    }

    [Fact]
    public void A_query_shows_the_built_query_string()
    {
        var query = new QueryCollection(new Dictionary<string, StringValues>(StringComparer.OrdinalIgnoreCase)
        {
            ["page"] = "2",
            ["sort"] = "asc"
        });
        var routeState = new RouteState { Path = "/guides/routing", Query = query };

        var html = new LiveHost(() => GoQueryDemo, TestServices.Default(routeState: routeState))
            .RenderAsLiveRoot();

        Assert.Contains("page=2", html);
        Assert.Contains("sort=asc", html);
    }

    [Fact]
    public void SetQuery_from_a_handler_adds_the_key_to_the_RouteState()
    {
        var routeState = new RouteState { Path = "/guides/routing" };
        var nav = new Navigator(routeState);

        TestNavigator.RunHandler(nav, () => Go.With("page", "1"));

        Assert.True(routeState.Query.ContainsKey("page"));
    }

    [Fact]
    public void RemoveQuery_from_a_handler_drops_the_key()
    {
        var initial =
            new QueryCollection(
                new Dictionary<string, StringValues>(StringComparer.OrdinalIgnoreCase) { ["page"] = "2" });
        var routeState = new RouteState { Path = "/guides/routing", Query = initial };
        var nav = new Navigator(routeState);

        TestNavigator.RunHandler(nav, () => Go.Without("page"));

        Assert.False(routeState.Query.ContainsKey("page"));
    }

    [Fact]
    public void ClearQuery_from_a_handler_empties_the_query()
    {
        var initial = new QueryCollection(new Dictionary<string, StringValues>(StringComparer.OrdinalIgnoreCase)
        {
            ["a"] = "1",
            ["b"] = "2"
        });
        var routeState = new RouteState { Path = "/guides/routing", Query = initial };
        var nav = new Navigator(routeState);

        TestNavigator.RunHandler(nav, () => Go.Without());

        Assert.Equal(0, routeState.Query.Count);
    }
}
