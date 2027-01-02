using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>Two hosts in one process, each with its own live options: the work of each reads its own.</summary>
public sealed class PathBasePerHostTests
{
    [Fact]
    public void The_work_of_each_host_reads_that_hosts_path_base()
    {
        using var first = new ServiceCollection().AddSingleton<HostLiveOptions>().BuildServiceProvider();
        using var second = new ServiceCollection().AddSingleton<HostLiveOptions>().BuildServiceProvider();
        LiveOptions.UseForHost(first, "/first/");
        LiveOptions.UseForHost(second, "second");

        string inFirst, inSecond;
        using (Ambient.Enter(first))
        {
            inFirst = LiveOptions.PathBase;
        }

        using (Ambient.Enter(second))
        {
            inSecond = LiveOptions.PathBase;
        }

        Assert.Equal(("/first", "/second"), (inFirst, inSecond));
    }

    [Fact]
    public void The_work_of_each_host_builds_its_bundle_as_that_host_minifies_it()
    {
        using var development = new ServiceCollection().AddSingleton<HostLiveOptions>().BuildServiceProvider();
        using var production = new ServiceCollection().AddSingleton<HostLiveOptions>().BuildServiceProvider();
        LiveOptions.DefaultMinifyForHost(development, minify: false);
        LiveOptions.DefaultMinifyForHost(production, minify: true);

        bool? inDevelopment, inProduction;
        using (Ambient.Enter(development))
        {
            inDevelopment = LiveOptions.MinifyScopedAssets;
        }

        using (Ambient.Enter(production))
        {
            inProduction = LiveOptions.MinifyScopedAssets;
        }

        Assert.Equal((false, true), (inDevelopment, inProduction));
    }

    [Fact]
    public async Task A_flows_own_path_base_is_not_another_flows()
    {
        using var deployed = LiveOptions.Use("/mine");

        Task<string> elsewhere;
        using (ExecutionContext.SuppressFlow())
        {
            elsewhere = Task.Run(static () => LiveOptions.PathBase, TestContext.Current.CancellationToken);
        }
        var there = await elsewhere;

        Assert.Equal("/mine", LiveOptions.PathBase);
        Assert.NotEqual("/mine", there);
    }
}
