using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Wasm.Tests.Hosting;

// The page and the worker of a browser app, in one process: a call to an [OffThread] method goes through the interceptor
// the build wrote at its call site to OffThreadDispatch, and the line between page and worker is a channel that hands
// the frame to the worker's executor — the whole path but postMessage. Without a worker (RemoteContractRegistry.OffThread
// null) the same call runs on the thread pool, as on a server.
//
// One class, so its tests — which set the process-wide worker and the gate — run one after another.
public sealed class OffThreadDispatchTests
{
    [Fact]
    public async Task An_off_thread_call_is_answered_by_the_worker_in_the_pages_language()
    {
        using var app = new BrowserApp();
        var previous = CultureInfo.CurrentCulture;

        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu-HU");
        string answer;
        try
        {
            answer = await OffThreadSamples.WhereAmI("sheet");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.Equal("sheet on the worker in hu-HU", answer);
        Assert.Equal(1, app.Channel.Calls);
    }

    [Fact]
    public async Task A_byte_array_crosses_beside_the_json_rather_than_as_base64()
    {
        using var app = new BrowserApp();
        var bytes = Enumerable.Range(0, 100_000).Select(static i => (byte)(i % 251)).ToArray();

        var sum = await OffThreadSamples.SumBytes(bytes);

        Assert.Equal(bytes.Sum(static b => (long)b), sum);
        var header = Header(app.Channel.LastFrame!);
        Assert.True(header.Length < 1_000, $"the header was {header.Length} bytes: the array went into the JSON");
        Assert.Contains("\"m\":{\"bytes\":0}", header, StringComparison.Ordinal);
        Assert.Equal(bytes.Length + header.Length + sizeof(int), app.Channel.LastFrame!.Length);
    }

    [Fact]
    public async Task A_byte_array_result_comes_back_whole()
    {
        using var app = new BrowserApp();

        var reversed = await OffThreadSamples.Reversed([1, 2, 3, 250]);

        Assert.Equal([250, 3, 2, 1], reversed);
    }

    [Fact]
    public async Task A_service_parameter_is_the_workers_own_and_never_crosses()
    {
        using var app = new BrowserApp();
        using var pages = new HttpClient { BaseAddress = new Uri("https://page.example/") };

        var answer = await OffThreadSamples.Shout("hi", [1, 2, 3], pages);

        Assert.Equal("HI 3 https://shop.example/", answer);
        Assert.DoesNotContain("page.example", Header(app.Channel.LastFrame!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_carried_argument_left_null_is_refused_by_the_worker_under_its_name()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => OffThreadSamples.Hire(null!));

        Assert.Equal(["Applicant"], Assert.Single(thrown.Failures).Fields);
    }

    [Fact]
    public async Task A_validation_failure_in_the_worker_is_the_pages_validation_exception()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => OffThreadSamples.Refuse("Email"));

        var failure = Assert.Single(thrown.Failures);
        Assert.Equal("Not like that.", failure.Message);
        Assert.Equal(["Email"], failure.Fields);
    }

    [Fact]
    public async Task An_apps_conflict_in_the_worker_is_a_conflict_on_the_page_with_its_sentence_and_every_part_of_its_failures()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<Conflict>(() => OffThreadSamples.Decline("conflict"));

        var failure = Assert.Single(thrown.Failures);
        Assert.Equal("The slot is taken.", thrown.Sentence);
        Assert.Equal(["Slot"], failure.Fields);
        Assert.Equal(["Dock"], failure.Marked!);
        Assert.Equal("rules", failure.Source);
    }

    [Fact]
    public async Task An_apps_not_found_in_the_worker_is_a_not_found_on_the_page_saying_what_is_missing()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<NotFound>(() => OffThreadSamples.Decline("missing"));

        Assert.Equal("There is no such dock.", thrown.Sentence);
    }

    [Fact]
    public async Task An_apps_forbidden_in_the_worker_is_a_forbidden_on_the_page_with_its_sentence()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<Forbidden>(() => OffThreadSamples.Decline("refused"));

        Assert.IsNotType<NotAdmitted>(thrown);
        Assert.Equal("Only the office may close it.", Assert.Single(thrown.Failures).Message);
    }

    [Fact]
    public async Task An_authorize_refusal_in_the_worker_keeps_what_it_required_and_that_nobody_was_signed_in()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAsync<NotAdmitted>(() => OffThreadSamples.Decline("unadmitted"));

        Assert.False(thrown.IsAuthenticated);
        Assert.Equal("Decline requires a signed-in user, and nobody is signed in.", thrown.Message);
    }

    [Fact]
    public async Task Any_other_exception_in_the_worker_is_a_remote_dispatch_failure_with_its_text_and_type()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAsync<RemoteDispatchException>(() => OffThreadSamples.Break("the sheet is empty"));

        Assert.Contains("the sheet is empty", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(typeof(InvalidOperationException).FullName, thrown.ProblemType);
        Assert.Contains("OffThreadSamples.Break", thrown.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_the_worker_hands_back_reaches_the_page_with_its_name_and_type()
    {
        using var app = new BrowserApp();

        var download = await OffThreadSamples.Export("periods.csv");

        using var content = new MemoryStream();
        await download.WriteTo(content, TestContext.Current.CancellationToken);
        Assert.Equal(("periods.csv", "text/csv"), (download.FileName, download.ContentType));
        Assert.Equal("a;b\n1;2\n", Encoding.UTF8.GetString(content.ToArray()));
    }

    [Fact]
    public async Task A_method_that_gives_up_in_the_worker_is_a_cancellation_on_the_page()
    {
        using var app = new BrowserApp();

        var thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => OffThreadSamples.GiveUp("nothing left to read"));

        Assert.Equal("nothing left to read", thrown.Message);
    }

    [Fact]
    public async Task The_methods_token_is_the_work_in_progresss_cancellation_in_the_worker()
    {
        using var app = new BrowserApp();

        var hears = await OffThreadSamples.Hears(TestContext.Current.CancellationToken);

        Assert.True(hears);
    }

    [Fact]
    public async Task The_pages_validator_refuses_an_argument_before_the_call_leaves_for_the_worker()
    {
        var validator = new NamesRequired();
        using var app = new BrowserApp(validator: validator);

        var thrown = await Assert.ThrowsAsync<FieldsRefused>(() => OffThreadSamples.Hire(new Applicant("")));

        Assert.Equal(["Name them."], thrown.Errors["Name"]);
        Assert.Equal(0, app.Channel.Calls);
    }

    [Fact]
    public async Task An_argument_the_pages_validator_admits_goes_on_to_the_worker()
    {
        var validator = new NamesRequired();
        using var app = new BrowserApp(validator: validator);

        var answer = await OffThreadSamples.Hire(new Applicant("Ada"));

        Assert.Equal("hired Ada", answer);
        Assert.Equal(1, validator.Asked);
    }

    [Fact]
    public async Task A_number_or_a_string_is_never_put_to_the_pages_validator()
    {
        var validator = new NamesRequired();
        using var app = new BrowserApp(validator: validator);

        await OffThreadSamples.WhereAmI("sheet");

        Assert.Equal(0, validator.Asked);
    }

    [Fact]
    public async Task Cancelling_cancels_the_methods_token_in_the_worker_and_restarts_nothing()
    {
        // A grace no loaded runner outlasts: what is asserted is that a worker that answers is not restarted, so the test
        // waits for that answer rather than for a fixed time.
        using var app = new BrowserApp(grace: TimeSpan.FromSeconds(30));
        using var cancellation = new CancellationTokenSource();
        var call = OffThreadSamples.WaitPolitely(7, cancellation.Token);
        await app.Gate.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(await app.Gate.Cancelled.Task.WaitAsync(TestContext.Current.CancellationToken));
        await app.Channel.Answered.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, app.Channel.Cancels);
        Assert.Equal(0, app.Channel.Restarts);
    }

    [Fact]
    public async Task A_cancelled_method_that_never_yields_answers_the_caller_at_once_and_has_its_worker_restarted()
    {
        using var app = new BrowserApp();
        using var cancellation = new CancellationTokenSource();
        var call = Called(() => OffThreadSamples.Grind(3), cancellation.Token);
        await app.Gate.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        await app.Channel.Restarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, app.Channel.Restarts);
        app.Gate.Release.Set();
    }

    [Fact]
    public async Task A_call_waiting_on_a_worker_that_restarts_fails_rather_than_hanging()
    {
        using var app = new BrowserApp();
        var call = OffThreadSamples.Grind(4);
        await app.Gate.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        app.Channel.Restart();

        var thrown = await Assert.ThrowsAsync<RemoteDispatchException>(() => call);
        Assert.Contains("stopped before it answered", thrown.Message, StringComparison.Ordinal);
        app.Gate.Release.Set();
    }

    [Fact]
    public async Task Without_a_worker_an_off_thread_method_runs_on_the_pool_so_the_sessions_thread_is_never_held()
    {
        var gate = Gate.Current = new Gate();
        var session = new SessionContext();
        var previous = SynchronizationContext.Current;
        Task<int> call;

        SynchronizationContext.SetSynchronizationContext(session);
        try
        {
            call = OffThreadSamples.Grind(9);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.False(call.IsCompleted);
        await gate.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(Environment.CurrentManagedThreadId, gate.Thread);
        Assert.Null(gate.Context);
        gate.Release.Set();
        Assert.Equal(9, await call);
    }

    [Fact]
    public async Task Without_a_worker_a_service_parameter_is_the_callers_own()
    {
        using var pages = new HttpClient { BaseAddress = new Uri("https://page.example/") };

        var answer = await OffThreadSamples.Shout("hi", [1, 2], pages);

        Assert.Equal("HI 2 https://page.example/", answer);
    }

    [Fact]
    public async Task Without_a_worker_the_methods_token_is_still_the_work_in_progresss_cancellation()
    {
        using var cancellation = new CancellationTokenSource();

        var hears = await OffThreadSamples.Hears(cancellation.Token);

        Assert.True(hears);
    }

    private static string Header(byte[] frame) =>
        Encoding.UTF8.GetString(frame, sizeof(int), BinaryPrimitives.ReadInt32LittleEndian(frame));

    // A method with no token of its own is cancelled through the work in progress's, as a page's component is.
    private static Task<int> Called(Func<Task<int>> call, CancellationToken cancellationToken)
    {
        using var ambient = Ambient.Enter(cancellationToken);
        return call();
    }

    // What a live session's handler runs under: a context of its own, which the method must not be held on.
    private sealed class SessionContext : SynchronizationContext;

    private sealed class BrowserApp : IDisposable
    {
        private static readonly TimeSpan ShortGrace = TimeSpan.FromMilliseconds(100);

        private readonly ServiceProvider _page;
        private readonly ServiceProvider _worker;

        public BrowserApp(TimeSpan? grace = null, IPayloadValidator? validator = null)
        {
            Gate.Current = Gate;
            _worker = new ServiceCollection()
                .AddSingleton<WorkerSide>()
                .AddSingleton(static _ => new HttpClient { BaseAddress = new Uri("https://shop.example/") })
                .BuildServiceProvider();
            Channel = new InProcessChannel(new OffThreadWorker(_worker));
            var page = new ServiceCollection();
            if (validator is not null)
            {
                page.AddSingleton<IPayloadValidator>(validator);
            }

            _page = page.BuildServiceProvider();
            RemoteContractRegistry.OffThread = new OffThreadDispatch(Channel, grace ?? ShortGrace, _page);
        }

        public Gate Gate { get; } = new();

        public InProcessChannel Channel { get; }

        public void Dispose()
        {
            RemoteContractRegistry.OffThread = null;
            Gate.Release.Set();
            _page.Dispose();
            _worker.Dispose();
        }
    }

    private sealed class InProcessChannel(OffThreadWorker worker) : IOffThreadChannel
    {
        private readonly ConcurrentDictionary<int, TaskCompletionSource<byte[]>> _pending = new();
        private int _calls;
        private int _cancels;
        private int _restarts;

        public int Calls => _calls;

        public int Cancels => _cancels;

        public int Restarts => _restarts;

        public byte[]? LastFrame { get; private set; }

        public TaskCompletionSource Restarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // The worker answered a call: what the page's grace waits for before it would restart the worker.
        public TaskCompletionSource Answered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<byte[]> Call(int id, byte[] frame)
        {
            Interlocked.Increment(ref _calls);
            LastFrame = frame;
            var answer = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = answer;
            _ = Task.Run(async () =>
            {
                var reply = await worker.Handle(id, frame);
                if (_pending.TryRemove(id, out var waiting))
                {
                    waiting.TrySetResult(reply);
                }

                Answered.TrySetResult();
            });
            return answer.Task;
        }

        public void Cancel(int id)
        {
            Interlocked.Increment(ref _cancels);
            worker.Cancel(id);
        }

        public void Restart()
        {
            Interlocked.Increment(ref _restarts);
            foreach (var id in _pending.Keys)
            {
                if (_pending.TryRemove(id, out var waiting))
                {
                    waiting.TrySetException(new InvalidOperationException("The worker was restarted."));
                }
            }

            Restarted.TrySetResult();
        }

        public void Warm()
        {
        }
    }
}
