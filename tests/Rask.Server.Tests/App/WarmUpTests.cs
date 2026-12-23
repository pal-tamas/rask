using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core;

namespace Rask.Server.Tests.App;

/// <summary>
///     A <see cref="RaskApp" /> does its first-use work as it starts, before it listens, so its health check answers once
///     that is done and the first person after a deploy does not pay for it (Eszaf, 2026-12-22: 0.9 s quiet, up to 70 s
///     with the CPU starved).
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class WarmUpTests
{
    [Fact]
    public async Task A_RaskApp_renders_a_page_before_the_host_has_started_listening()
    {
        WarmApp.Renders.Clear();
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Data.Off());
        var built = app.Build<WarmApp>();

        await built.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            // Rendered, and every time before the host said it had started: before the server listened, so before any
            // health check could have been answered.
            Assert.NotEmpty(WarmApp.Renders);
            Assert.All(WarmApp.Renders, Assert.False);
            Assert.Equal(RaskWarmUp.NotFoundPath, built.Services.GetRequiredService<RaskWarmUp>().Rendered);
        }
        finally
        {
            await built.StopAsync(TestContext.Current.CancellationToken);
        }
    }
}

/// <summary>A root that notes, each time it renders, whether its host had started yet.</summary>
public sealed partial class WarmApp(IHostApplicationLifetime lifetime) : Component
{
    internal static ConcurrentQueue<bool> Renders { get; } = new();

    protected override Component? HeadAssets => Title["warm"];

    protected override Component? Render()
    {
        Renders.Enqueue(lifetime.ApplicationStarted.IsCancellationRequested);
        return H1["warm"];
    }
}
