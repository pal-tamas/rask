using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Rask.Batteries;
using Rask.Cqrs;
using Rask.Data;
using Rask.Hosting.Shared;

namespace Rask.Jobs;

/// <summary>Registers background jobs into an <see cref="IServiceCollection"/>.</summary>
public static class RaskJobsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IJobs"/> and the background <see cref="JobProcessor{TContext}"/>. Map the
    /// tables with <c>modelBuilder.AddRaskJobs()</c> in <c>OnModelCreating</c>, register your context as an
    /// <see cref="IDbContextFactory{TContext}"/>, and add <c>AddRaskCqrs()</c> (jobs dispatch to their
    /// <see cref="IJobHandler{TJob}"/> through it). Idempotent.
    /// </summary>
    /// <remarks>
    /// <see cref="JobsOptions"/> reads the <c>Rask:Jobs</c> configuration section first (so
    /// <c>Rask__Jobs__MaxAttempts=5</c> in the environment works), then <paramref name="configure"/>, so code wins.
    /// A bad value fails the host's start, naming the key.
    /// </remarks>
    /// <typeparam name="TContext">The application <see cref="DbContext"/> that owns the jobs tables.</typeparam>
    public static IServiceCollection AddRaskJobs<TContext>(this IServiceCollection services, Action<JobsOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        // The schedule itself is not bound: a job carries it ([Every], [Daily], …), and the build hands it in
        // (JobSchedules). Rask:Jobs:<JobName> only overrides it. Every other property binds, and
        // RaskJobsOptionsBindingTests pins that each settable one does.
        services.AddRaskOptions("Rask:Jobs", static (section, o) => Bind(section, o), configure, validate: null);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<JobsOptions>, AdoptDeclaredSchedules>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JobsOptions>, JobsOptionsValidator>());
        // Rebuilt when Rask:Jobs changes, so a prune's Keep, read at each of its runs, follows an edited setting.
        services.TryAddSingleton<IOptionsChangeTokenSource<JobsOptions>>(static sp => new JobsOptionsReload(sp.GetService<IConfiguration>()));
        services.TryAddSingleton(Clock.TimeProvider); // Rask's clock, so Clock.Fake moves this battery's time too
        services.TryAddSingleton<JobMetrics>();
        services.TryAddSingleton<IJobs, JobBacklog<TContext>>();
        // What `dotnet App.dll rask jobs busy` answers, for the deploy that must not cut it.
        services.TryAddSingleton<IUninterruptibleWork, UninterruptibleWork<TContext>>();

        // What a user's bell reads (Ui.WorkNotices): their watched rows, per session, and who may hear their work live.
        services.TryAddScoped<IWorkBoard, JobWorkBoard<TContext>>();
        services.TryAddScoped<IWatchPolicy<WatchOwnWork>>(static scope => new OwnWorkPolicy(scope));

        // And for a browser half (a wasm-hosted app's): its bell reads the same rows, and opens the same watch, here.
        OwnWorkWire.Install();

        // An aggregate's On(E) its Configure declared b.Job<E>() for: the outbox's row enqueues it, and this job runs it.
        AggregateEventJob.Install();
        services.TryAddSingleton<IAggregateEventRoute, AggregateEventJobRoute>();

        // Before the processor, so an app whose model never mapped Job fails the boot with the line to
        // type rather than on the first enqueue. The processor itself tolerates a missing table — it has
        // to, because a freshly scaffolded app boots before its first migration has run — so it is the
        // wrong place to notice. See BatteryModelCheck: this reads the MODEL, never the database.
        services.AddHostedService<JobsModelCheck<TContext>>();

        // An aggregate's b.Prune(…): a recurring job of its own, put on the schedule before the processor's first poll —
        // and the mark that tells Rask.Data's boot check something here runs it.
        PruneJob.Install();
        services.TryAddSingleton<PruneRunner>();
        services.AddHostedService<PruneSchedules<TContext>>();

        // The poll is Rask's bookkeeping, not the application's query log, so it runs on a context
        // whose SQL logs at Debug — see HousekeepingContextFactory. Deduplicates on repeat, as
        // AddHostedService does.
        services.AddHousekeepingService<JobProcessor<TContext>, TContext>();
        return services;
    }

    /// <summary>
    /// Binds <c>Rask:Jobs</c> onto <paramref name="options"/>, including the one key the binder cannot do
    /// on its own: <see cref="TimeZoneInfo"/> has no converter, so <c>Rask__Jobs__TimeZone=Europe/Budapest</c>
    /// would otherwise be read, skipped, and silently leave every calendar schedule on UTC.
    /// </summary>
    private static void Bind(IConfiguration section, JobsOptions options)
    {
        section.Bind(options);
        BindLimits(section.GetSection("Limit"), options);
        BindPrunes(section.GetSection("Prune"), options);
        BindKeep(section, options);
        BindSchedules(section, options);

        if (section["TimeZone"] is not { Length: > 0 } id)
        {
            return;
        }

        try
        {
            options.TimeZone = TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException(
                $"Rask:Jobs:TimeZone is '{id}', which this machine has no time zone for. Use an IANA id such "
                + "as 'Europe/Budapest', or leave it unset for the app's own zone (Clock.Zone).",
                ex);
        }
    }

    /// <summary>
    /// Binds <c>Rask:Jobs:Limit:&lt;TypeName&gt;:After</c> and <c>…:IdleFor</c>: a dictionary keyed by the job's short type name,
    /// which the binder would read into nothing, because the limits are not a property the options expose.
    /// </summary>
    private static void BindLimits(IConfigurationSection limits, JobsOptions options)
    {
        foreach (var type in limits.GetChildren())
        {
            var rule = new JobLimit
            {
                After = Duration(type, "After"),
                IdleFor = Duration(type, "IdleFor"),
            };
            if (options.ConfiguredLimits.TryGetValue(type.Key, out var bound))
            {
                bound.Take(rule);
            }
            else
            {
                options.ConfiguredLimits[type.Key] = rule;
            }
        }
    }

    /// <summary>
    /// Binds <c>Rask:Jobs:Prune:&lt;Aggregate&gt;:Keep|At|Every|Off</c> onto <see cref="JobsOptions.Prune" />, keyed by the
    /// pruned aggregate's name — a lookup the binder cannot fill, since it makes each entry on first use.
    /// </summary>
    private static void BindPrunes(IConfigurationSection prunes, JobsOptions options)
    {
        foreach (var aggregate in prunes.GetChildren())
        {
            var settings = options.Prune[aggregate.Key];
            settings.Keep = Duration(aggregate, "Keep") ?? settings.Keep;
            settings.Every = Duration(aggregate, "Every") ?? settings.Every;
            settings.At = TimeOfDay(aggregate, "At") ?? settings.At;
            if (aggregate["Off"] is { Length: > 0 } off)
            {
                settings.Off = bool.TryParse(off, out var isOff)
                    ? isOff
                    : throw new InvalidOperationException(
                        $"{aggregate.Path}:Off is '{off}', which is neither true nor false.");
            }
        }
    }

    /// <summary>
    /// Binds <c>Rask:Jobs:Keep</c>: how long a job that ran is kept — the one retention of the job table, which
    /// <c>Rask:Jobs:Prune:Job:Keep</c> no longer says.
    /// </summary>
    private static void BindKeep(IConfigurationSection section, JobsOptions options)
    {
        if (section.GetSection("Prune:Job")["Keep"] is { Length: > 0 })
        {
            throw new InvalidOperationException(
                $"{section.Path}:Prune:Job:Keep is no longer read: how long a job that ran is kept is {section.Path}:Keep.");
        }

        if (Duration(section, "Keep") is { } keep)
        {
            options.Prune["Job"].Keep = keep;
        }
    }

    /// <summary>
    /// Binds <c>Rask:Jobs:&lt;JobName&gt;:Every|At|Off</c>: every key of the section that is not a setting of the options
    /// is a scheduled job's name. One that names no scheduled job is refused at start (JobsOptionsValidator).
    /// </summary>
    private static void BindSchedules(IConfigurationSection section, JobsOptions options)
    {
        foreach (var job in section.GetChildren().Where(static c => !JobsOptions.SettingNames.Contains(c.Key)))
        {
            var settings = new JobScheduleSettings
            {
                Every = Duration(job, "Every"),
                At = TimeOfDay(job, "At"),
                Off = Switch(job, "Off") ?? false,
            };
            if (settings is { Every: not null, At: not null })
            {
                throw new InvalidOperationException(
                    $"{job.Path} sets both Every and At: a job runs on one schedule. Keep one of them.");
            }

            options.Schedules[job.Key] = settings;
        }
    }

    private static bool? Switch(IConfigurationSection section, string key)
    {
        if (section[key] is not { Length: > 0 } value)
        {
            return null;
        }

        return bool.TryParse(value, out var on)
            ? on
            : throw new InvalidOperationException($"{section.Path}:{key} is '{value}', which is neither true nor false.");
    }

    private static TimeOnly? TimeOfDay(IConfigurationSection prune, string key)
    {
        if (prune[key] is not { Length: > 0 } value)
        {
            return null;
        }

        return TimeOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var time)
            ? time
            : throw new InvalidOperationException(
                $"{prune.Path}:{key} is '{value}', which is not a time of day. Write it as hh:mm: '04:00' is four in the morning.");
    }

    private static TimeSpan? Duration(IConfigurationSection type, string key)
    {
        if (type[key] is not { Length: > 0 } value)
        {
            return null;
        }

        return TimeSpan.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var duration)
            ? duration
            : throw new InvalidOperationException(
                $"{type.Path}:{key} is '{value}', which is not a duration. Write it as hh:mm:ss: '00:30:00' is thirty "
                + "minutes, '7.00:00:00' seven days.");
    }
}
