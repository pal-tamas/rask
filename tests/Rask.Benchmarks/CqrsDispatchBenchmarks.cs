using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Benchmarks;

// Measures the per-publish cost of the reflection-free event fan-out (Rask.Core's Events): one event to two handlers.
// Allocations here are the registry lookup and the handlers' resolution; there is no reflection or MakeGenericType
// on the path.
[MemoryDiagnoser]
public class CqrsDispatchBenchmarks
{
    private IEvents _dispatcher;

    [GlobalSetup]
    public void Setup()
    {
        var services = new ServiceCollection();
        services.AddRaskEvents();
        _dispatcher = services.BuildServiceProvider().GetRequiredService<IEvents>();
    }

    [Benchmark]
    public Task Publish() => _dispatcher.Publish(new BenchPinged(1));
}

public sealed record BenchPinged(int Value) : IEvent;

public sealed class BenchPingedA : IEventHandler<BenchPinged>
{
    public Task Handle(BenchPinged notification) => Task.CompletedTask;
}

public sealed class BenchPingedB : IEventHandler<BenchPinged>
{
    public Task Handle(BenchPinged notification) => Task.CompletedTask;
}
