using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Endpoints;

// The path base is the host's: a host mounted under one, beside a host at the root in the same process, writes its
// prefix into its own pages' runtime tag and never into the other's.
public sealed class PathBaseRunsAloneTests
{
    [Fact]
    public async Task Two_hosts_side_by_side_each_write_their_own_path_base()
    {
        using var mounted = RaskTestHost.Create<TestApp>(pathBase: "/uj");
        using var atTheRoot = RaskTestHost.Create<TestApp>();

        var underThePrefix = await mounted.Http.GetStringAsync("/uj/", TestContext.Current.CancellationToken);
        var atRoot = await atTheRoot.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("data-rask-base=\"/uj/\"", underThePrefix, StringComparison.Ordinal);
        Assert.DoesNotContain("/uj", atRoot, StringComparison.Ordinal);
    }
}
