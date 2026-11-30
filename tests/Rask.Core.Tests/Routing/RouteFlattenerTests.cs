using Rask.Core.Routing;

namespace Rask.Core.Tests.Routing;

using static Rask.Core.Tests.Markup;

public partial class RouteFlattenerTests
{
    [Fact]
    public void A_single_level_flattens_to_one_leaf_per_route()
    {
        var roots = new[] { new Route(typeof(HomePage), "/"), new Route(typeof(UserPage), "/users/{id}") };

        var leaves = RouteFlattener.Flatten(roots);

        Assert.Equal(2, leaves.Count);
        Assert.Contains(leaves, l => l.FullTemplate == "/" && l.Chain.Count == 1 && l.Chain[0] == typeof(HomePage));
        Assert.Contains(leaves, l => l.FullTemplate == "/users/{id}" && l.Chain[0] == typeof(UserPage));
    }

    [Fact]
    public void Nested_routes_join_their_templates_and_build_the_chain()
    {
        var roots = new[]
        {
            new Route(typeof(DashPage), "/dashboard",
                new[]
                {
                    new Route(typeof(DashHome), ""), new Route(typeof(DashOverview), "overview"),
                    new Route(typeof(DashSettings), "settings/{tab}")
                })
        };

        var leaves = RouteFlattener.Flatten(roots);

        Assert.Equal(3, leaves.Count);
        Assert.Contains(leaves,
            l => l.FullTemplate == "/dashboard" && l.Chain.SequenceEqual(new[] { typeof(DashPage), typeof(DashHome) }));
        Assert.Contains(leaves,
            l => l.FullTemplate == "/dashboard/overview" &&
                 l.Chain.SequenceEqual(new[] { typeof(DashPage), typeof(DashOverview) }));
        Assert.Contains(leaves,
            l => l.FullTemplate == "/dashboard/settings/{tab}" &&
                 l.Chain.SequenceEqual(new[] { typeof(DashPage), typeof(DashSettings) }));
    }

    [Fact]
    public void Three_deep_routes_flatten_to_the_full_chain()
    {
        var roots = new[]
        {
            new Route(typeof(DashPage), "/a",
                new[] { new Route(typeof(DashOverview), "b", new[] { new Route(typeof(DeepLeaf), "c") }) })
        };

        var leaves = RouteFlattener.Flatten(roots);

        var only = Assert.Single(leaves);
        Assert.Equal("/a/b/c", only.FullTemplate);
        Assert.Equal(new[] { typeof(DashPage), typeof(DashOverview), typeof(DeepLeaf) }, only.Chain);
    }

    [Fact]
    public void A_literal_sorts_before_a_parameter_regardless_of_declaration_order()
    {
        var roots = new[] { new Route(typeof(UserPage), "/users/{id}"), new Route(typeof(UserNew), "/users/new") };

        var leaves = RouteFlattener.Flatten(roots);

        Assert.Equal("/users/new", leaves[0].FullTemplate);
        Assert.Equal("/users/{id}", leaves[1].FullTemplate);
    }

    [Theory]
    [InlineData("", "", "/")]
    [InlineData("/", "", "/")]
    [InlineData("", "/", "/")]
    [InlineData("/dashboard", "", "/dashboard")]
    [InlineData("/dashboard", "overview", "/dashboard/overview")]
    [InlineData("/dashboard", "/overview", "/dashboard/overview")]
    [InlineData("/dashboard/", "overview", "/dashboard/overview")]
    [InlineData("/users/{id}", "posts/{postId}", "/users/{id}/posts/{postId}")]
    public void Combining_templates_normalises_slashes(string parent, string child, string expected) =>
        Assert.Equal(expected, RouteFlattener.Combine(parent, child));

    private sealed partial class HomePage : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class UserPage : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class UserNew : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class DashPage : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class DashHome : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class DashOverview : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class DashSettings : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class DeepLeaf : Component
    {
        protected override Component? Render() => Span;
    }
}
