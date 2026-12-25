#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Routing;

namespace Rask.Core.Tests.Routing;

/// <summary>Two hosts in one process, each built with a table of its own: the work of each resolves against its own.</summary>
public sealed class RouteTablePerHostTests
{
    [Fact]
    public void The_work_of_each_host_reads_the_routes_that_host_was_built_with()
    {
        using var first = HostWith(new RouteRegistration(typeof(FirstPage), "/first", null));
        using var second = HostWith(new RouteRegistration(typeof(SecondPage), "/second", null));

        IReadOnlyList<Route> inFirst, inSecond;
        using (Ambient.Enter(first))
        {
            inFirst = RouteRegistry.BuildTree();
        }

        using (Ambient.Enter(second))
        {
            inSecond = RouteRegistry.BuildTree();
        }

        Assert.Equal(typeof(FirstPage), Assert.Single(inFirst).PageType);
        Assert.Equal(typeof(SecondPage), Assert.Single(inSecond).PageType);
    }

    [Fact]
    public void A_tests_own_table_is_read_by_its_flow_and_never_written_into_the_process_table()
    {
        using var routes = RouteTable.Isolate();

        routes.Replace(this, [new RouteRegistration(typeof(FirstPage), "/first", null)]);

        Assert.Equal(typeof(FirstPage), Assert.Single(RouteRegistry.BuildTree()).PageType);
        Assert.DoesNotContain(RouteTable.Process.BuildTree(), route => route.PageType == typeof(FirstPage));
    }

    // Built in a flow with a table of its own, as a test builds its host: the host keeps that table.
    private static ServiceProvider HostWith(RouteRegistration route)
    {
        using var routes = RouteTable.Isolate();
        routes.Replace(typeof(RouteTablePerHostTests), [route]);
        return new ServiceCollection().AddSingleton(RouteTable.ForHost()).BuildServiceProvider();
    }

    private sealed class FirstPage : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class SecondPage : Component
    {
        protected override Component? Render() => this;
    }
}
