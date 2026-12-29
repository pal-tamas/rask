using Rask.Core;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra apps predate framework-managed <head>

namespace Rask.Server.Tests.Endpoints;

// A component's query starts its fetch where it is read and never returns it to a lifecycle hook, so the
// quiescence pass cannot see it the way it sees an awaited Mount. Without the hand-over at the
// property read, a query-backed page serves its spinner as the first paint and as the whole document
// a crawler sees — which is the exact problem quiescence exists to solve, unsolved for the framework's
// own way of fetching data.
public class QueryQuiescenceTests
{
    [Fact]
    public async Task The_first_response_waits_for_a_query_that_has_nothing_to_show()
    {
        using var host = RaskTestHost.Create<QueryPageApp>();

        var body = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("orders-loaded", body);
        Assert.DoesNotContain("orders-loading", body);
    }
}

public sealed partial class QueryPageApp : Component
{
    private Query<string> Orders => Query(async ct =>
    {
        await Task.Delay(30, ct);
        return "orders-loaded";
    });

    protected override Component? HeadAssets => Title["query-page"];

    protected override Component? Render() =>
        Div[Orders.State is Loading ? "orders-loading" : Orders.Data ?? "no-data"];
}
