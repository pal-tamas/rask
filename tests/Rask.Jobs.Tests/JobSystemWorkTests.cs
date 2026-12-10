using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Data;

namespace Rask.Jobs.Tests;

/// <summary>A job that says whether it runs as the system.</summary>
public sealed record WhoRuns(string Tag) : IJob;

/// <summary>Records <c>Current.IsSystem</c> for the run, and logs a line of its own.</summary>
public sealed class WhoRunsHandler(Recorder recorder, ILogger<WhoRunsHandler> logger) : IJobHandler<WhoRuns>
{
    public Task Handle(WhoRuns job)
    {
        recorder.Add($"{job.Tag}:{(Current.IsSystem ? "system" : "user")}");
        logger.LogInformation("Ran {Tag}", job.Tag);
        return Task.CompletedTask;
    }
}

/// <summary>Every line logged, by category, with the scopes it was logged in.</summary>
public sealed class ActorLog : ILoggerProvider, ISupportExternalScope
{
    private readonly List<(string Category, IReadOnlyList<string> Scopes)> _lines = [];
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public IReadOnlyList<(string Category, IReadOnlyList<string> Scopes)> Lines
    {
        get { lock (_lines) { return [.. _lines]; } }
    }

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ActorLog owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var scopes = new List<string>();
            owner._scopes.ForEachScope(static (scope, list) => list.Add(scope?.ToString() ?? ""), scopes);
            lock (owner._lines) { owner._lines.Add((category, scopes)); }
        }
    }
}

/// <summary>A job nobody enqueued — a recurring job, work at startup — is the system's; one a user enqueued is theirs.</summary>
public sealed class JobSystemWorkTests
{
    private static readonly Guid Ada = new("5a1d7f0e-2b3c-4d5e-8f90-0000000000aa");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_nobody_enqueued_runs_as_the_system_and_a_users_job_does_not()
    {
        var recorder = new Recorder();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"), services: s => s.AddSingleton(recorder), cancellationToken: Ct);
        using var jobs = Jobs.Fake();

        await Jobs.Enqueue(new WhoRuns("nobody's"), Ct);
        using (Current.UseUser(Ada))
        {
            await Jobs.Enqueue(new WhoRuns("a user's"), Ct);
        }
        await jobs.Run(Ct);

        Assert.Equal(["nobody's:system", "a user's:user"], recorder.Values);
        Assert.False(Current.IsSystem);
    }

    [Fact]
    public async Task Every_line_a_job_logs_says_who_it_runs_as()
    {
        var recorder = new Recorder();
        var logs = new ActorLog();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"),
            services: s => s.AddSingleton(recorder).AddSingleton<ILoggerProvider>(logs),
            cancellationToken: Ct);
        using var jobs = Jobs.Fake();

        await Jobs.Enqueue(new WhoRuns("nobody's"), Ct);
        using (Current.UseUser(Ada))
        {
            await Jobs.Enqueue(new WhoRuns("a user's"), Ct);
        }
        await jobs.Run(Ct);

        var actors = logs.Lines
            .Where(static l => l.Category == typeof(WhoRunsHandler).FullName)
            .Select(static l => l.Scopes.Single(static s => s.StartsWith("actor=", StringComparison.Ordinal)))
            .ToList();
        Assert.Equal(["actor=system", $"actor={Ada:D}"], actors);
    }

    [Fact]
    public async Task A_job_that_throws_leaves_no_system_work_behind()
    {
        var recorder = new Recorder();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite("Data Source=:memory:"), services: s => s.AddSingleton(recorder), cancellationToken: Ct);
        using var jobs = Jobs.Fake();

        await Jobs.Enqueue(new FailsAsTheSystem(), Ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.Run(Ct));

        Assert.Equal(["threw:system"], recorder.Values);
        Assert.False(Current.IsSystem);
    }
}

/// <summary>A job nobody enqueued that throws.</summary>
public sealed record FailsAsTheSystem : IJob;

/// <summary>Records that it ran as the system, then throws.</summary>
public sealed class FailsAsTheSystemHandler(Recorder recorder) : IJobHandler<FailsAsTheSystem>
{
    public Task Handle(FailsAsTheSystem job)
    {
        recorder.Add($"threw:{(Current.IsSystem ? "system" : "user")}");
        return Task.FromException(new InvalidOperationException("the round failed"));
    }
}
