using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core;
using Rask.Core.Components;
using Rask.Tests.Shared;

namespace Rask.Mailing.Tests;

/// <summary>A tiny email body component, to prove a Rask component renders to the HTML body.</summary>
public sealed partial class GreetingEmail : Component
{
    /// <summary>Who the greeting addresses. Required, so it is the step that opens the chain.</summary>
    public required string Name { get; set; }

    protected override Component? Render() => Text.Value($"Hello, {Name}!");
}

/// <summary>A mail whose body is the greeting: markup is written in a component, a test or a mail.</summary>
public sealed partial class GreetingMail(string name) : Mail
{
    protected override string Subject => "Hi";

    protected override Component Body() => GreetingEmail.Name(name);
}

/// <summary>
/// A fake <see cref="IMailSender"/> that records what it was asked to deliver and can be told to fail a
/// number of attempts (to exercise retry/dead-letter) or always fail.
/// </summary>
public sealed class RecordingMailSender : IMailSender
{
    private readonly List<OutgoingMail> _sent = [];
    private int _attempts;

    /// <summary>Fail this many attempts before succeeding.</summary>
    public int FailFirst { get; set; }

    /// <summary>Fail every attempt.</summary>
    public bool AlwaysFail { get; set; }

    /// <summary>
    /// When set, the send parks on <see cref="Release"/> instead of completing — standing in for an SMTP
    /// conversation still in flight when the host is asked to stop. <see cref="Entered"/> signals that the
    /// send has actually begun, so a test never races the poll loop.
    /// </summary>
    public TaskCompletionSource? Release { get; set; }

    /// <summary>Signalled once a gated send has started. Pairs with <see cref="Release"/>.</summary>
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IReadOnlyList<OutgoingMail> Sent
    {
        get { lock (_sent) { return _sent.ToArray(); } }
    }

    public int Attempts => Volatile.Read(ref _attempts);

    public async Task Send(OutgoingMail mail, CancellationToken cancellationToken = default)
    {
        var n = Interlocked.Increment(ref _attempts);
        if (AlwaysFail || n <= FailFirst)
        {
            throw new InvalidOperationException("smtp boom");
        }

        if (Release is { } gate)
        {
            Entered.TrySetResult();
            // Observes the token, so a grace expiry actually cancels the send — a sender that ignored its
            // token could not be cancelled at all and would prove nothing about the grace period.
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_sent) { _sent.Add(mail); }
    }
}

public sealed class MailDbContext(DbContextOptions<MailDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskMail();
}

/// <summary>Builds a real-SQLite service provider, its database in memory and its own unless a test brings one, wired for mail, with a controllable clock and a fake sender.</summary>
public sealed class MailHarness : IAsyncDisposable
{
    private static readonly Lock FirstUse = new();

    private readonly ServiceProvider _provider;
    private readonly InMemorySqlite? _owned;

    /// <param name="configure">Deviations from the default options.</param>
    /// <param name="sender">The sender to deliver through; a fresh <see cref="RecordingMailSender" /> when omitted.</param>
    /// <param name="connectionString">
    ///     A database the caller owns. Omitted, the harness opens one of its own in memory — which is every test but the
    ///     one that needs a second connection to be kept out of an open transaction (<c>MailDbTransactionTests</c>).
    /// </param>
    public MailHarness(Action<MailOptions>? configure = null, RecordingMailSender? sender = null, string? connectionString = null)
    {
        _owned = connectionString is null ? new InMemorySqlite() : null;
        connectionString ??= _owned!.ConnectionString;
        Clock = new ManualClock();
        Sender = sender ?? new RecordingMailSender();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);   // registered first so AddRaskMail' TryAddSingleton keeps it
        services.AddSingleton<IMailSender>(Sender);    // ditto — overrides the built-in sender selection
        services.AddRaskMail<MailDbContext>(o =>
        {
            o.From = "noreply@example.com";
            o.FromName = "Example";
            o.PollInterval = TimeSpan.FromMilliseconds(20);
            configure?.Invoke(o);
        });
        services.AddDbContextFactory<MailDbContext>(o => o.UseSqlite(connectionString));

        _provider = services.BuildServiceProvider();

        // A plain EF Core context on plain UseSqlite, which no Rask extension reaches: every harness of the run shares
        // its model, and EF Core 11.0.0 builds the model's tables on the first GetRelationalModel, racing between
        // threads (dotnet/efcore#39216; a Rask-configured context builds them with the model, RelationalModelUpFront).
        // Built here, one harness at a time, before any test of the run touches the model.
        lock (FirstUse)
        {
            using var db = NewContext();
            db.Database.EnsureCreated();
            _ = db.Model.GetRelationalModel();
        }
    }

    public ManualClock Clock { get; }

    public RecordingMailSender Sender { get; }

    public IMail Queue => _provider.GetRequiredService<IMail>();

    public IHostedService Processor =>
        _provider.GetServices<IHostedService>().OfType<MailProcessor<MailDbContext>>().Single();

    public MailDbContext NewContext() =>
        _provider.GetRequiredService<IDbContextFactory<MailDbContext>>().CreateDbContext();

    public async Task<int> CountMailAsync()
    {
        await using var db = NewContext();
        return await db.Set<QueuedMail>().CountAsync();
    }

    public async Task<QueuedMail> SingleMailAsync()
    {
        await using var db = NewContext();
        return await db.Set<QueuedMail>().SingleAsync();
    }

    /// <summary>Polls <paramref name="condition"/> until true; advances the fake clock each tick so backed-off retries become due.</summary>
    public async Task WaitUntilAsync(Func<Task<bool>> condition, bool advanceClock = false, TimeSpan? timeout = null)
    {
        // The suite's hang ceiling, not a number of this harness's own: a wait ends the moment its condition holds, and the
        // first test of the suite pays EF Core's model build and the JIT under a gate running ~50 test hosts at once —
        // 13 s once, against the 10 s this used to allow (WaitFor.HangCeiling's remarks).
        var deadline = DateTime.UtcNow + (timeout ?? Rask.TestSupport.WaitFor.HangCeiling);
        while (!await condition())
        {
            if (advanceClock)
            {
                Clock.Advance(TimeSpan.FromMinutes(2));
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition not met in time.");
            }

            await Task.Delay(20);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        if (_owned is not null)
        {
            await _owned.DisposeAsync();
        }
    }
}
