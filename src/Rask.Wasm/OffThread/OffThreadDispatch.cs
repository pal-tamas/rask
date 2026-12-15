using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Wasm;

// The page's side of [OffThread]: where the interceptor at an [OffThread] method's call site hands the call
// (RemoteContractRegistry.OffThread), as the method's generated contract and the arguments it carries.
//
// The page's validator checks each argument it can before the call leaves, because the worker has none of the app's
// validators. Then the call is encoded, sent, and its answer decoded — or the call is cancelled.
//
// Cancelling answers the caller at once and asks the worker to cancel the method's token. A method that never looks at
// it (a synchronous Xlsx.Read) cannot hear that, so if the worker has not answered within the grace it is restarted:
// a page that asked to stop must not keep a core busy, and keep the next call waiting, for work nobody wants.
//
// The validator comes from the services it was made with, else from the page's own at the time of the call (the work
// in progress's): the wiring makes this before the page's container exists.
internal sealed class OffThreadDispatch(IOffThreadChannel channel, TimeSpan grace, IServiceProvider? services = null) : IRemoteDispatch
{
    internal static readonly TimeSpan DefaultGrace = TimeSpan.FromSeconds(1);

    private readonly Lock _gate = new();
    private int _next;

    // The cancelled calls whose methods have not yet stopped. A call sent meanwhile would queue behind one of them in a
    // worker that is about to be restarted, and fail with it; it waits instead — at most the grace — and goes to
    // whichever worker is left.
    private Task _settling = Task.CompletedTask;

    internal IOffThreadChannel Channel => channel;

    public async Task<TResult> Send<TResult>(RemoteContract contract, object message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var answer = await Call(contract, message, cancellationToken).ConfigureAwait(false);
        return OffThreadAnswer.Read<TResult>(contract, answer);
    }

    public async Task Send(RemoteContract contract, object message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var answer = await Call(contract, message, cancellationToken).ConfigureAwait(false);
        OffThreadAnswer.Read<object?>(contract, answer);
    }

    // [OffThread] carries a method's call. An event is published where it happened.
    public Task Publish(RemoteContract contract, object e, CancellationToken cancellationToken) =>
        throw new NotSupportedException("An event is published where it happened; [OffThread] carries a method's call.");

    // An empty token takes the work in progress's: leaving the page cancels a call its component made without one.
    private async Task<byte[]> Call(RemoteContract contract, object message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken = Ambient.Or(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await Admit(message).ConfigureAwait(false);

        var frame = await OffThreadRequest.Write(contract, message, cancellationToken).ConfigureAwait(false);
        await Settled().WaitAsync(cancellationToken).ConfigureAwait(false);
        var id = Interlocked.Increment(ref _next);
        var call = channel.Call(id, frame);

        // A call the caller stopped waiting for still settles, and its fault must not go unobserved.
        _ = call.ContinueWith(
            static settled => _ = settled.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        // The cancellation is heard where the wait ends, not through a registration of its own: WaitAsync's runs first,
        // and the await it ends would dispose a second one before it ran.
        try
        {
            return await call.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Stop(id, call);
            throw;
        }
        catch (Exception lost)
        {
            throw new RemoteDispatchException(
                $"'{contract.Name}' did not finish: the worker running it stopped before it answered.", lost)
            {
                MessageName = contract.Name,
            };
        }
    }

    // What the page's validator says of each argument it can check — a record the method is given, not a number or a
    // byte[] — said before the call leaves the page. The generated carrier lists exactly those.
    private async Task Admit(object message)
    {
        if (message is not IEnumerable<object> arguments
            || (services ?? Ambient.Services)?.GetService<IRemoteRequestValidator>() is not { } validator)
        {
            return;
        }

        foreach (var argument in arguments)
        {
            var errors = await validator.Validate(argument).ConfigureAwait(false);
            if (errors.Count > 0)
            {
                throw new FieldsRefused(errors);
            }
        }
    }

    private Task Settled()
    {
        lock (_gate)
        {
            return _settling;
        }
    }

    private void Stop(int id, Task<byte[]> call)
    {
        channel.Cancel(id);
        var stopping = RestartUnlessStopped(call);
        lock (_gate)
        {
            _settling = _settling.IsCompleted ? stopping : Task.WhenAll(_settling, stopping);
        }
    }

    private async Task RestartUnlessStopped(Task<byte[]> call)
    {
        using var timer = new CancellationTokenSource();
        var settled = await Task.WhenAny(call, Task.Delay(grace, timer.Token)).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
        if (settled != call)
        {
            channel.Restart();
        }
    }
}
