using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Wasm.Tests.Hosting;

// The worker's .NET end, as rask-worker.ts drives it: Start with the app's assembly, then a frame in and a frame out.
public sealed class OffThreadHostTests
{
    private const string ShoutKey = "Rask.Wasm.Tests.Hosting.OffThreadSamples.Shout(string, byte[], System.Net.Http.HttpClient)";

    [Fact]
    public async Task A_started_worker_answers_a_frame_with_the_method_and_an_http_client_on_the_pages_origin()
    {
        await OffThreadHost.Start(typeof(OffThreadHostTests).Assembly.GetName().Name!, "en-US", "https://shop.example/");
        Assert.True(RemoteContractRegistry.TryGet("Rask.Wasm.Tests:" + ShoutKey, out var contract));
        var call = Activator.CreateInstance(contract!.MessageType, "hi", new byte[] { 1, 2, 3 })!;
        var frame = await OffThreadRequest.Write(contract, call, TestContext.Current.CancellationToken);

        var answer = await OffThreadHost.Run(1, frame);

        Assert.Equal("HI 3 https://shop.example/", OffThreadAnswer.Read<string>(contract, answer));
    }

    [Fact]
    public void The_contract_of_a_call_is_named_after_the_calling_assembly_and_the_method()
    {
        var names = RemoteContractRegistry.All.Select(static c => c.Name);

        var shout = names.Where(static n => n.EndsWith(ShoutKey, StringComparison.Ordinal));

        Assert.Equal(["Rask.Wasm.Tests:" + ShoutKey], shout);
    }

    [Fact]
    public async Task The_workers_container_holds_no_dispatcher_since_a_method_runs_by_its_contract()
    {
        await using var services = OffThreadHost.Services("https://shop.example/");

        var dispatcher = services.GetService<IDispatcher>();

        Assert.Null(dispatcher);
        Assert.NotNull(services.GetService<HttpClient>());
    }

    [Fact]
    public void Off_the_browser_the_wiring_registers_nothing_and_leaves_the_methods_where_they_are()
    {
        var services = new ServiceCollection();

        OffThreadWiring.Add(services, new OffThreadOptions { Warm = true });

        Assert.Empty(services);
    }
}
