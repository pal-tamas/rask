using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.DataMode;
using Rask.Values;

namespace Rask.Server.Tests.DataMode;

/// <summary>
///     The calls a data channel test sends, registered through the seam the frozen call sites will use, and what
///     each one saw: how often it ran, in which order, whether it was cancelled.
/// </summary>
internal sealed class DataProbe
{
    private int _counted;

    /// <summary>Opened by a test to let <c>Gate</c> and <c>Held</c> finish.</summary>
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Set once <c>Gate</c> or <c>Held</c> has started.</summary>
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Set when <c>Held</c> saw its call cancelled.</summary>
    public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>What the writes recorded, in the order they ran.</summary>
    public ConcurrentQueue<string> Trail { get; } = new();

    /// <summary>How many times <c>Count</c> and <c>Gate</c> ran.</summary>
    public int Counted => Volatile.Read(ref _counted);

    /// <summary>Who each call ran as.</summary>
    public ConcurrentQueue<string?> Users { get; } = new();

    public void Register(IServiceCollection services) => DataCallSites.Register(
            services,
            "Generated",
            writes: false,
            (args, user, scope, _) => ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                new { n = args.GetProperty("n").GetInt32(), user = user.Identity?.Name, scoped = scope is not null }))))
        .AddDataCall("Echo", DataCallKind.Read, call => ValueTask.FromResult(DataReply.Of(call.Args)))
        .AddDataCall("Who", DataCallKind.Read, call =>
        {
            Users.Enqueue(call.User.Identity?.Name);
            return ValueTask.FromResult<DataReply>(DataReply.Done);
        })
        .AddDataCall("Held", DataCallKind.Read, HeldAsync)
        .AddDataCall("InARequest", DataCallKind.Read, static _ => ValueTask.FromResult(Json(Ambient.Services is not null)))
        .AddDataCall("Saved", DataCallKind.Read, _ => ValueTask.FromResult(Json(Counted)))
        .AddDataCall("Trail", DataCallKind.Read, _ => ValueTask.FromResult(Json(Trail.ToArray())))
        .AddDataCall("Big", DataCallKind.Read, call =>
            ValueTask.FromResult(Json(new string('é', call.Args.GetProperty("size").GetInt32()) + "😀")))
        .AddDataCall("Throws", DataCallKind.Read, _ => throw new InvalidOperationException("broken"))
        .AddDataCall("Count", DataCallKind.Write, _ => ValueTask.FromResult(Json(Interlocked.Increment(ref _counted))))
        .AddDataCall("Gate", DataCallKind.Write, GateAsync)
        .AddDataCall("Slow", DataCallKind.Write, async _ =>
        {
            await Task.Delay(200);
            Trail.Enqueue("slow");
            return DataReply.Done;
        })
        .AddDataCall("Fast", DataCallKind.Write, _ =>
        {
            Trail.Enqueue("fast");
            return ValueTask.FromResult<DataReply>(DataReply.Done);
        })
        .AddDataCall("Refuses", DataCallKind.Write, _ => throw UnprocessableContent.Of(Problem.Whole("That name is taken.")));

    private static DataReply Json<T>(T value) => new DataReply.Ok(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));

    private async ValueTask<DataReply> HeldAsync(DataCall call)
    {
        Started.TrySetResult();
        try
        {
            await Release.Task.WaitAsync(call.Cancelled);
            return DataReply.Done;
        }
        catch (OperationCanceledException)
        {
            Cancelled.TrySetResult();
            throw;
        }
    }

    private async ValueTask<DataReply> GateAsync(DataCall _)
    {
        Started.TrySetResult();
        await Release.Task;
        return Json(Interlocked.Increment(ref _counted));
    }
}
