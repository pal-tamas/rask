using Rask.Core.Routing;

namespace Rask.Core.Tests.Routing;

[Collection("RouteRegistry")]
public class RouteRegistryTests : IDisposable
{
    private readonly RouteTable _routes = RouteTable.Isolate();

    public void Dispose() => _routes.Dispose();

    [Fact]
    public void With_no_registrations_the_tree_is_empty() => Assert.Empty(RouteRegistry.BuildTree());

    [Fact]
    public void Flat_registrations_are_all_roots()
    {
        _routes.Add(new[]
        {
            new RouteRegistration(typeof(A), "/a", null), new RouteRegistration(typeof(B), "/b", null)
        });

        var tree = RouteRegistry.BuildTree();

        Assert.Equal(2, tree.Count);
        Assert.Contains(tree, r => r.PageType == typeof(A) && r.Template == "/a");
        Assert.Contains(tree, r => r.PageType == typeof(B) && r.Template == "/b");
        Assert.All(tree, r => Assert.True(r.SubRoutes is null || r.SubRoutes.Count == 0));
    }

    [Fact]
    public void Nested_registrations_build_children_under_their_parent()
    {
        _routes.Add(new[]
        {
            new RouteRegistration(typeof(A), "/a", null), new RouteRegistration(typeof(B), "b", typeof(A)),
            new RouteRegistration(typeof(C), "c", typeof(A))
        });

        var tree = RouteRegistry.BuildTree();

        var root = Assert.Single(tree);
        Assert.Equal(typeof(A), root.PageType);
        Assert.NotNull(root.SubRoutes);
        Assert.Equal(2, root.SubRoutes!.Count);
        Assert.Contains(root.SubRoutes, r => r.PageType == typeof(B));
        Assert.Contains(root.SubRoutes, r => r.PageType == typeof(C));
    }

    [Fact]
    public void An_orphan_child_is_dropped_from_the_tree()
    {
        _routes.Add(new[]
        {
            new RouteRegistration(typeof(A), "/a", null),
            new RouteRegistration(typeof(B), "b", typeof(C)) // C never registered
        });

        var tree = RouteRegistry.BuildTree();

        var root = Assert.Single(tree);
        Assert.Equal(typeof(A), root.PageType);
        Assert.DoesNotContain(tree, r => r.PageType == typeof(B));
    }

    [Fact]
    public void The_tree_is_cached_across_calls()
    {
        _routes.Add(new[] { new RouteRegistration(typeof(A), "/a", null) });

        var first = RouteRegistry.BuildTree();
        var second = RouteRegistry.BuildTree();

        Assert.Same(first, second);
    }

    [Fact]
    public void Adding_after_building_the_tree_invalidates_the_cache()
    {
        _routes.Add(new[] { new RouteRegistration(typeof(A), "/a", null) });
        var first = RouteRegistry.BuildTree();

        _routes.Add(new[] { new RouteRegistration(typeof(B), "/b", null) });
        var second = RouteRegistry.BuildTree();

        Assert.NotSame(first, second);
        Assert.Equal(2, second.Count);
    }

    private sealed class A : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class B : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class C : Component
    {
        protected override Component? Render() => this;
    }
}
