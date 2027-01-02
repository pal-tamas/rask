using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Jobs.Tests;

// ── Test jobs + handlers. ────────────────────────────────────────────────────────────────────────────────
// These are top-level purely for readability; nesting is fine now that the generator keys registrations on
// the runtime metadata name rather than a C# display string. See KeywordNamespaceJob.cs for the shape that
// used to dead-letter, and Outer.NestedJob below for the '+'-vs-'.' case.

public sealed record RecordJob(string Value) : IJob;

public sealed record FailingJob : IJob;

public sealed record TickJob : IJob;

/// <summary>
/// A job whose handler deletes the highest-numbered still-pending job row — i.e. one that is sitting in the
/// very batch currently being drained. Stands in for anything that writes to the jobs table underneath the
/// processor: a manual SQL fix, an ops dashboard's "delete", a cleanup script.
/// </summary>
public sealed record SaboteurJob : IJob;

/// <summary>A job whose handler parks until the test releases it — the lever for the shutdown-grace tests.</summary>
public sealed record GateJob : IJob;

/// <summary>
/// A job whose handler throws <see cref="OperationCanceledException"/> from its <em>own</em> reasoning, with
/// no shutdown in progress. Pins the catch-filter: only a cancellation that coincides with the host stopping
/// is an interruption; this one is an ordinary failure and must count an attempt.
/// </summary>
public sealed record SelfCancellingJob : IJob;

/// <summary>Latches for driving a handler across a shutdown: entered → (test acts) → released → completed.</summary>
public sealed class Gate
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class GateJobHandler(Gate gate) : IJobHandler<GateJob>
{
    public async Task Handle(GateJob command)
    {
        gate.Entered.TrySetResult();
        // Observes the token, so a grace expiry actually cancels it — a handler that ignored its token
        // could not be cancelled at all and would prove nothing about the grace period.
        await gate.Release.Task.WaitAsync(Current.Cancellation).ConfigureAwait(false);
        gate.Completed.TrySetResult();
    }
}

public sealed class SelfCancellingJobHandler : IJobHandler<SelfCancellingJob>
{
    public Task Handle(SelfCancellingJob command) =>
        throw new OperationCanceledException("the handler gave up on its own");
}

/// <summary>Thread-safe sink the job handlers write to (they run on the processor's background thread).</summary>
public sealed class Recorder
{
    private readonly List<string> _values = [];
    private int _ticks;

    public IReadOnlyList<string> Values
    {
        get { lock (_values) { return _values.ToArray(); } }
    }

    public int Ticks => Volatile.Read(ref _ticks);

    public void Add(string value)
    {
        lock (_values) { _values.Add(value); }
    }

    public void Tick() => Interlocked.Increment(ref _ticks);
}

public sealed class RecordJobHandler(Recorder recorder) : IJobHandler<RecordJob>
{
    public Task Handle(RecordJob command)
    {
        recorder.Add(command.Value);
        return Task.CompletedTask;
    }
}

/// <summary>Records who the handler ran for, as <c>CurrentUser.Id</c> sees it.</summary>
public sealed record WhoAmIJob(string Tag) : IJob;

public sealed class WhoAmIJobHandler(Recorder recorder) : IJobHandler<WhoAmIJob>
{
    public Task Handle(WhoAmIJob command)
    {
        recorder.Add($"{command.Tag}:{CurrentUser.Id?.ToString() ?? "nobody"}");
        return Task.CompletedTask;
    }
}

public sealed class FailingJobHandler : IJobHandler<FailingJob>
{
    public Task Handle(FailingJob command) =>
        throw new InvalidOperationException("boom");
}

public sealed class TickJobHandler(Recorder recorder) : IJobHandler<TickJob>
{
    public Task Handle(TickJob command)
    {
        recorder.Tick();
        return Task.CompletedTask;
    }
}

public sealed class SaboteurJobHandler(IDbContextFactory<JobsDbContext> factory) : IJobHandler<SaboteurJob>
{
    public async Task Handle(SaboteurJob command)
    {
        await using var db = await factory.CreateDbContextAsync(Current.Cancellation).ConfigureAwait(false);
        var doomed = await db.Set<Job>()
            .Where(j => j.ProcessedAt == null)
            .OrderByDescending(j => j.Id)
            .Select(j => j.Id)
            .FirstOrDefaultAsync(Current.Cancellation)
            .ConfigureAwait(false);

        if (doomed != Guid.Empty)
        {
            await db.Set<Job>().Where(j => j.Id == doomed).ExecuteDeleteAsync(Current.Cancellation).ConfigureAwait(false);
        }
    }
}

public sealed class JobsDbContext(DbContextOptions<JobsDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskJobs();
}

/// <summary>Builds a real-SQLite service provider wired for jobs, with a controllable clock.</summary>
public sealed class JobsHarness : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    // The database this harness made, and so holds open and closes; null when it joined another harness's.
    private readonly InMemorySqlite? _ownDb;

    /// <param name="configure">The jobs options the test sets.</param>
    /// <param name="start">The clock's first reading.</param>
    /// <param name="connectionString">
    ///     Another harness's <see cref="ConnectionString" />, to stand a second instance over the same database, or one
    ///     the test keeps itself; null gives this harness a database of its own, in memory.
    /// </param>
    /// <param name="services">Extra registrations for the container.</param>
    /// <param name="dispatcher">Whether the container has Rask's events (AddRaskEvents); a job runs without them.</param>
    public JobsHarness(
        Action<JobsOptions>? configure = null, DateTimeOffset? start = null, string? connectionString = null,
        Action<IServiceCollection>? services = null, bool dispatcher = true)
    {
        if (connectionString is null)
        {
            _ownDb = new InMemorySqlite();
            connectionString = _ownDb.ConnectionString;
        }

        ConnectionString = connectionString;
        Clock = new ManualClock(start);

        var collection = new ServiceCollection();
        services?.Invoke(collection);
        RegisterJobs(collection, configure, dispatcher);
        _provider = collection.BuildServiceProvider();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    private void RegisterJobs(ServiceCollection services, Action<JobsOptions>? configure, bool dispatcher)
    {
        services.AddLogging(b => b.AddProvider(new CapturingLoggerProvider(Logs)));
        services.AddSingleton(Recorder);
        services.AddSingleton(Gate);
        services.AddSingleton(Lanes);
        services.AddSingleton(Pulses);
        services.AddSingleton<TimeProvider>(Clock); // registered first so AddRaskJobs' TryAddSingleton keeps it
        if (dispatcher)
        {
            services.AddRaskEvents();
        }

        services.AddRaskJobs<JobsDbContext>(o =>
        {
            o.PollInterval = TimeSpan.FromMilliseconds(20);
            configure?.Invoke(o);
        });
        services.AddDbContextFactory<JobsDbContext>(o => o.UseSqlite(ConnectionString).AddInterceptors(Commands));
    }

    /// <summary>The connection string of the database the harness's contexts open; a second harness may share it.</summary>
    public string ConnectionString { get; }

    /// <summary>Every formatted log message the processor wrote, for asserting on diagnostics.</summary>
    public System.Collections.Concurrent.ConcurrentBag<string> Logs { get; } = [];

    public ManualClock Clock { get; }

    /// <summary>Every query the jobs' contexts read with — counted, and failed on purpose when a test says so.</summary>
    public CommandCounter Commands { get; } = new();

    public Recorder Recorder { get; } = new();

    /// <summary>Latches for <see cref="GateJob"/>, so a test can hold a handler open across a shutdown.</summary>
    public Gate Gate { get; } = new();

    /// <summary>Latches for <see cref="LaneJob"/>, one pair per tag.</summary>
    public LaneGate Lanes { get; } = new();

    /// <summary>The test's lever on a <see cref="ChattyJob"/>: each pulse makes it report progress once.</summary>
    public Pulses Pulses { get; } = new();

    public IJobs Queue => _provider.GetRequiredService<IJobs>();

    /// <summary>Resolves a service from the harness's container.</summary>
    public T Get<T>() where T : notnull => _provider.GetRequiredService<T>();

    /// <summary>Resolves a service from the harness's container, or null when it has none.</summary>
    public T? Find<T>() where T : class => _provider.GetService<T>();

    /// <summary>Starts the processor, waits for <paramref name="until"/>, and stops it again.</summary>
    public async Task RunUntilAsync(Func<bool> until, TimeSpan? timeout = null)
    {
        await Processor.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(() => Task.FromResult(until()), timeout);
        }
        finally
        {
            await Processor.StopAsync(CancellationToken.None);
        }
    }

    public IHostedService Processor => Jobs;

    /// <summary>
    /// The processor, typed — so a test can drive <c>ClaimAsync</c> directly instead of racing two
    /// background services and hoping the interleaving it wants actually happens.
    /// </summary>
    public JobProcessor<JobsDbContext> Jobs =>
        _provider.GetServices<IHostedService>().OfType<JobProcessor<JobsDbContext>>().Single();

    public JobsDbContext NewContext() =>
        _provider.GetRequiredService<IDbContextFactory<JobsDbContext>>().CreateDbContext();

    public async Task<int> CountJobsAsync()
    {
        await using var db = NewContext();
        return await db.Set<Job>().CountAsync();
    }

    public async Task<Job> SingleJobAsync()
    {
        await using var db = NewContext();
        return await db.Set<Job>().SingleAsync();
    }

    /// <summary>
    /// How many attempts have finished. <see cref="Job.Attempts"/> counts attempts *started* — the claim
    /// increments it, so a job that kills the process still counts toward MaxAttempts — which means it goes
    /// up before the attempt is over. The lease is what says "over": the claim takes it and the outcome
    /// hands it back, so an unclaimed row has no attempt in flight.
    /// </summary>
    /// <remarks>
    /// This is the predicate to wait on before acting on an attempt's outcome — including before stopping
    /// the processor, which rolls back the claim of anything it still holds. Not keyed on
    /// <see cref="Job.Error"/>: a failure leaves it set, and the *next* claim doesn't clear it, so "Attempts
    /// went up and Error is non-null" is briefly true while attempt N+1 is still running.
    /// </remarks>
    public async Task<int> FinishedAttemptsAsync()
    {
        var job = await SingleJobAsync();
        return job.ClaimToken is null ? job.Attempts : job.Attempts - 1;
    }

    public async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        TimeSpan? timeout = null,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        var limit = timeout ?? Rask.TestSupport.WaitFor.HangCeiling;
        var deadline = DateTime.UtcNow + limit;
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                // Named, because the alternative is a timeout that says nothing and an assertion twenty
                // lines later that blames the wrong thing.
                throw new TimeoutException($"`{expression}` was still false after {limit}.");
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Waits until the processor's watch has looked at the running jobs twice more — so whatever the clock now says has been
    /// seen by a whole look, started after the test moved it.
    /// </summary>
    public Task WatchedAsync()
    {
        var seen = Jobs.Looks;
        return WaitUntilAsync(() => Task.FromResult(Jobs.Looks >= seen + 2));
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        if (_ownDb is not null)
        {
            await _ownDb.DisposeAsync();
        }
    }
}

/// <summary>Collects formatted log messages so a test can assert on what the processor actually said.</summary>
internal sealed class CapturingLoggerProvider(System.Collections.Concurrent.ConcurrentBag<string> sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(sink);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(System.Collections.Concurrent.ConcurrentBag<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            sink.Add(formatter(state, exception));
        }
    }
}

/// <summary>Counts the queries read through the jobs' contexts, and fails or holds the ones a test names.</summary>
public sealed class CommandCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    private int _reads;

    /// <summary>How many queries have been read since the counter started.</summary>
    public int Reads => Volatile.Read(ref _reads);

    /// <summary>A query this says yes to fails, as a database that is briefly away fails it.</summary>
    public Func<string, bool>? Fail { get; set; }

    /// <summary>
    ///     A query this hands a task for waits for that task before it reaches the database: the test's lever on the moment
    ///     between a write being asked for and its landing. Null, or a null task, holds nothing.
    /// </summary>
    public Func<string, Task?>? Hold { get; set; }

    /// <summary>
    ///     A write (an <c>UPDATE</c>, a <c>DELETE</c>) this hands a task for waits for that task before it reaches the
    ///     database: the lever on the moment between a claim's look at the due rows and its update of them.
    /// </summary>
    public Func<string, Task?>? HoldWrite { get; set; }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
        System.Data.Common.DbCommand command,
        Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (HoldWrite?.Invoke(command.CommandText) is { } held)
        {
            await held.ConfigureAwait(false);
        }

        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken).ConfigureAwait(false);
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command,
        Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        Interlocked.Increment(ref _reads);
        if (Fail?.Invoke(command.CommandText) == true)
        {
            throw new InvalidOperationException("The database is away (a test said so).");
        }

        if (Hold?.Invoke(command.CommandText) is { } held)
        {
            await held.ConfigureAwait(false);
        }

        return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken).ConfigureAwait(false);
    }
}
