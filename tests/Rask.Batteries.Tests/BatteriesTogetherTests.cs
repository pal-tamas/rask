using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Core;
using Rask.Data;
using Rask.Jobs;
using Rask.Mailing;
using Rask.Outbox;
using Rask.Tests.Shared;

namespace Rask.Batteries.Tests;

// Inside Rask.* the bare words are the namespaces; an app, outside it, writes `Outbox.Fake()` and `Jobs.Fake()` with no alias.
using Jobs = Rask.Jobs.Jobs;
using Outbox = Rask.Outbox.Outbox;

public sealed record OrderPlaced(string Customer) : IEvent;

public sealed record SendReceipt(string Customer) : IJob;

/// <summary>The outbox's part: hands the slow work to the job queue, through the facade.</summary>
public sealed class QueueReceipt : IDurableHandler<OrderPlaced>
{
    public async Task Handle(OrderPlaced e) => await Jobs.Enqueue(new SendReceipt(e.Customer));
}

/// <summary>The job's part: sends the mail, through the facade.</summary>
public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
{
    public async Task Handle(SendReceipt command) =>
        await Mail.Send(Mail.Message.To(command.Customer).Subject("Your receipt").Html("<p>Thank you.</p>"));
}

/// <summary>The smallest root a <see cref="RaskApp" /> can serve.</summary>
public sealed partial class TogetherApp : Component
{
    protected override Component? Render() => H1["ok"];
}

/// <summary>Stands in for SMTP, and records who each email was sent for.</summary>
public sealed class ReceiptInbox : IMailSender
{
    public ConcurrentQueue<(string To, Guid? SentFor)> Received { get; } = [];

    public Task Send(OutgoingMail mail, CancellationToken cancellationToken = default)
    {
        Received.Enqueue((mail.To[0].Address, CurrentUser.Id));
        return Task.CompletedTask;
    }
}

/// <summary>
///     One flow across the batteries, on a real <see cref="RaskApp" /> with its real processors: an event is
///     published, the outbox runs its durable handler, the handler enqueues a job, the job sends mail — each
///     step through a static facade with nothing injected, and each for the user who started it.
/// </summary>
public sealed class BatteriesTogetherTests
{
    [Fact]
    public async Task Publishing_an_order_mails_a_receipt_for_the_user_who_placed_it()
    {
        var alice = Guid.NewGuid();
        var inbox = new ReceiptInbox();
        await using var database = new InMemorySqlite();
        var app = Built(database.ConnectionString, inbox);
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>()
                         .CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            using (var session = app.Services.CreateScope())
            using (Current.UseUser(alice))
            {
                await session.ServiceProvider.GetRequiredService<IEvents>()
                    .Publish(new OrderPlaced("ann@example.com"), TestContext.Current.CancellationToken);
            }

            await Rask.TestSupport.WaitFor.True(() => !inbox.Received.IsEmpty, "the receipt never arrived");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(("ann@example.com", alice), Assert.Single(inbox.Received));
    }

    // What an E2E host does: it answers its health check, and the test makes the schema after that. Every poll before
    // then read a table that was not there, and the jobs, the mail queue and the outbox each said so as an error, with
    // the database's own error beside it, every poll ("no such table: outbox_messages"). They wait for the schema
    // instead, with one line each at Information, and do the work once it is there.
    [Fact]
    public async Task An_app_started_before_its_schema_is_made_waits_for_it_with_one_information_line_and_then_does_the_work()
    {
        var inbox = new ReceiptInbox();
        var logs = new ConcurrentQueue<(LogLevel Level, string Category, string Message)>();
        await using var database = new InMemorySqlite();
        var app = Built(database.ConnectionString, inbox, logs);

        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            // Each battery has polled the database with no tables in it: said once, at Information, that it waits — or, as
            // before, failed.
            await Rask.TestSupport.WaitFor.True(
                () => logs.Any(static l => l.Level >= LogLevel.Error)
                      || logs.Count(static l => l.Message.Contains("waits for its schema", StringComparison.Ordinal)) >= 3,
                "the batteries never polled the database");

            await using (var db = await app.Services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>()
                             .CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            using (var session = app.Services.CreateScope())
            {
                await session.ServiceProvider.GetRequiredService<IEvents>()
                    .Publish(new OrderPlaced("ann@example.com"), TestContext.Current.CancellationToken);
            }

            await Rask.TestSupport.WaitFor.True(() => !inbox.Received.IsEmpty, "the receipt never arrived");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Assert.Empty(logs
            .Where(static l => l.Level >= LogLevel.Error || l.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
            .Select(static l => $"{l.Category}: {l.Message}"));
    }

    [Fact]
    public async Task The_same_flow_runs_on_the_fakes_alone_with_no_processor_and_no_database()
    {
        // A file on purpose: that it never appears is the proof that nothing opened the database.
        var file = Path.Combine(Path.GetTempPath(), $"rask-together-{Guid.NewGuid():N}.db");
        await using var app = Built($"Data Source={file};Pooling=False", new ReceiptInbox());
        using var session = app.Services.CreateScope();
        using var work = Ambient.Enter(session.ServiceProvider);
        using var outbox = Outbox.Fake();
        using var jobs = Jobs.Fake();
        using var mail = Mail.Fake();

        await Events.Publish(new OrderPlaced("ann@example.com"), TestContext.Current.CancellationToken);
        await outbox.Run(TestContext.Current.CancellationToken);
        await jobs.Run(TestContext.Current.CancellationToken);

        outbox.Stored<OrderPlaced>().Once();
        jobs.Enqueued<SendReceipt>().Once();
        mail.Sent().To("ann@example.com").Once();
        Assert.False(File.Exists(file));
    }

    private static Microsoft.AspNetCore.Builder.WebApplication Built(
        string connectionString, ReceiptInbox inbox, ConcurrentQueue<(LogLevel, string, string)>? logs = null)
    {
        var app = RaskApp.Create([], b =>
        {
            b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            if (logs is not null)
            {
                b.Logging.SetMinimumLevel(LogLevel.Debug);
                b.Logging.AddProvider(new QueueLogs(logs));
            }
        });
        app.Services.AddSingleton<IMailSender>(inbox);
        app.Configure(c =>
        {
            c.ConnectionString = connectionString;
            c.MigrateOnStart = false;
            c.Jobs.Configure(o => o.PollInterval = TimeSpan.FromMilliseconds(20));
            c.Mail.Configure(o =>
            {
                o.From = "shop@example.com";
                o.PollInterval = TimeSpan.FromMilliseconds(20);
            });
            c.Outbox.Configure(o => o.PollInterval = TimeSpan.FromMilliseconds(20));
        });
        return app.Build<TogetherApp>();
    }
}

/// <summary>Every line logged, with its level and category, for a test that asserts on what the batteries said.</summary>
internal sealed class QueueLogs(ConcurrentQueue<(LogLevel, string, string)> sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Logger(sink, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<(LogLevel, string, string)> sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            sink.Enqueue((logLevel, category, formatter(state, exception)));
        }
    }
}
