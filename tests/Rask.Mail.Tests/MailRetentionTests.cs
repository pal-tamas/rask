using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Background;
using Rask.Cqrs;
using Rask.Data;
using Rask.Values;

namespace Rask.Mailing.Tests;

/// <summary>
///     A sent mail is kept a month and then pruned by <c>QueuedMail</c>'s own <c>b.Prune(…)</c>: the rows the processor's
///     hourly purge deleted (sent, past the cutoff), now on the schedule every prune has by default, and a dead letter never.
/// </summary>
public sealed class MailRetentionTests : IDisposable
{
    private readonly InMemorySqlite _db = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly IDisposable _ambient;
    private ServiceProvider _provider = null!;

    public MailRetentionTests() => _ambient = AmbientClock.Use(_clock);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sent_mail_older_than_a_month_is_pruned_and_the_rest_is_kept()
    {
        Build();
        var now = _clock.GetUtcNow();
        var dead = Queued("dead", sentAt: null);
        dead.Attempts = 10;
        dead.Error = "smtp boom";

        await SeedAsync(Queued("old", now.AddDays(-31)), Queued("recent", now.AddDays(-29)), Queued("pending", sentAt: null), dead);

        await BatteryPrune.Run(_provider, "QueuedMail", Ct);

        Assert.Equal(["dead", "pending", "recent"], await SubjectsAsync());
    }

    [Fact]
    public async Task A_configured_keep_replaces_the_month()
    {
        Build(o => o.Prune["QueuedMail"].Keep = TimeSpan.FromDays(7));
        var now = _clock.GetUtcNow();

        await SeedAsync(Queued("old", now.AddDays(-8)), Queued("recent", now.AddDays(-6)));

        await BatteryPrune.Run(_provider, "QueuedMail", Ct);

        Assert.Equal(["recent"], await SubjectsAsync());
    }

    [Fact]
    public async Task The_prune_runs_daily_at_three_and_keeps_a_month_by_default()
    {
        Build();

        await BatteryPrune.Schedule(_provider, Ct);

        var prune = BatteryPrune.Of(_provider, "QueuedMail");
        Assert.Equal(("daily at 03:00", TimeSpan.FromDays(30)), (prune.Schedule!.ToString(), prune.Keep));
    }

    public void Dispose()
    {
        _provider?.Dispose();
        _ambient.Dispose();
        _db.Dispose();
    }

    private static QueuedMail Queued(string subject, DateTimeOffset? sentAt)
    {
        var mail = MailSerializer.ToQueuedMail(
            Mail.Message.To("ada@example.com").Subject(subject).Html("<p>hi</p>"), new EmailAddress("from@example.com"), Timestamp.Now, DateTime.UtcNow);
        mail.ProcessedAt = sentAt is { } at ? Timestamp.At(at) : null;
        return mail;
    }

    private void Build(Action<JobsOptions>? jobs = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddRaskCqrs();
        services.AddRaskData<MailDbContext>();
        services.AddRaskMail<MailDbContext>(o => o.From = "from@example.com");
        services.AddRaskJobs<MailDbContext>(jobs);
        services.AddDbContextFactory<MailDbContext>(o => o.UseSqlite(_db.ConnectionString));

        _provider = services.BuildServiceProvider();
        using var db = _provider.GetRequiredService<IDbContextFactory<MailDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
    }

    private async Task SeedAsync(params QueuedMail[] mails)
    {
        await using var db = await _provider.GetRequiredService<IDbContextFactory<MailDbContext>>().CreateDbContextAsync(Ct);
        db.Set<QueuedMail>().AddRange(mails);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<string>> SubjectsAsync()
    {
        await using var db = await _provider.GetRequiredService<IDbContextFactory<MailDbContext>>().CreateDbContextAsync(Ct);
        return await db.Set<QueuedMail>().Select(m => m.Subject).OrderBy(m => m).ToListAsync(Ct);
    }
}
