using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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

    // A database that cannot be reached when the host starts (down, wrong address) must not keep the host from
    // starting: the warm-up reports it as a Warning and the host listens, and the first request that needs the
    // database reports it there.
    [Fact]
    public async Task A_database_that_cannot_be_reached_at_start_is_a_warning_and_the_host_still_listens()
    {
        var logs = new ConcurrentQueue<(LogLevel Level, string Message)>();
        var app = RaskApp.Create([], b =>
        {
            b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            b.Logging.AddProvider(new CapturedLogs(logs));
        });
        app.Configure(c => c.Data.Off());
        app.Services.AddSingleton<IWarmUp>(new UnreachableDatabaseWarmUp());
        var built = app.Build<WarmApp>();

        await built.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            var address = Assert.Single(built.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses);
            using var http = new HttpClient();
            using var health = await http.GetAsync(new Uri(new Uri(address), "/health"), TestContext.Current.CancellationToken);

            Assert.True(health.IsSuccessStatusCode, $"/health answered {(int)health.StatusCode}");
            var warnings = logs.Where(static l => l.Level == LogLevel.Warning).Select(static l => l.Message).ToList();
            Assert.Contains(warnings, static m => m.Contains("Warming up the unreachable database", StringComparison.Ordinal));
        }
        finally
        {
            await built.StopAsync(TestContext.Current.CancellationToken);
        }
    }
}

/// <summary>A warm-up step that reads a database whose file cannot be opened, as a step does over one that is down.</summary>
internal sealed class UnreachableDatabaseWarmUp : IWarmUp
{
    public string Name => "the unreachable database";

    public async Task WarmUp(CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<DbContext>()
            .UseSqlite("Data Source=/no/such/directory/rask.db;Mode=ReadOnly")
            .Options;
        var db = new DbContext(options);
        await using (db.ConfigureAwait(false))
        {
            _ = await db.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").ToListAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>Every line logged, with its level, for a test that asserts on what the host said.</summary>
internal sealed class CapturedLogs(ConcurrentQueue<(LogLevel, string)> sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Logger(sink);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<(LogLevel, string)> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            sink.Enqueue((logLevel, formatter(state, exception)));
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
