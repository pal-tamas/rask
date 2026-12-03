using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask.Server.Tests.App;

/// <summary>A server host encrypts a <c>Secret</c> column with its Data Protection key ring, and hands it to what runs at start.</summary>
public sealed class DataProtectionSecretsTests
{
    private static ServiceProvider Host()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        DataHostSeams.Add(services);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task The_host_hands_its_key_ring_to_what_runs_outside_any_work_while_it_runs()
    {
        var before = SecretKeeping.Default;
        SecretKeeping.Default = null;
        using var host = Host();
        var start = host.GetServices<IHostedService>().OfType<SecretsAtStart>().Single();

        await start.StartAsync(TestContext.Current.CancellationToken);
        var running = SecretKeeping.Default;
        await start.StopAsync(TestContext.Current.CancellationToken);
        var stopped = SecretKeeping.Default;
        SecretKeeping.Default = before;

        Assert.Same(host.GetRequiredService<IDataProtectionProvider>(), running);
        Assert.Null(stopped);
    }
}
