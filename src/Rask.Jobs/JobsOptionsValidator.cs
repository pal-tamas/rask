using Microsoft.Extensions.Options;

namespace Rask.Jobs;

/// <summary>
/// Checks <see cref="JobsOptions"/> once <c>Rask:Jobs</c> and the callback have applied — at host start, so a
/// bad value fails fast, naming its key, rather than tearing down the host later.
/// </summary>
internal sealed class JobsOptionsValidator : IValidateOptions<JobsOptions>
{
    public ValidateOptionsResult Validate(string? name, JobsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        CheckPolling(options, failures);
        CheckRetries(options, failures);
        CheckShutdownGracePeriod(options.ShutdownGracePeriod, failures);
        CheckLimits(options, failures);

        CheckSchedules(options, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckPolling(JobsOptions options, List<string> failures)
    {
        if (options.PollInterval <= TimeSpan.Zero)
        {
            failures.Add("Rask:Jobs:PollInterval must be positive.");
        }

        // Capped because the claim sends the candidate ids as an IN list. EF translates a parameterized
        // Contains to json_each / = ANY / OPENJSON rather than one parameter per id, so the classic
        // 999/2100 ceilings shouldn't bite — this is the belt to that pair of braces.
        if (options.BatchSize is < 1 or > JobsOptions.MaxBatchSize)
        {
            failures.Add($"Rask:Jobs:BatchSize must be between 1 and {JobsOptions.MaxBatchSize}.");
        }

        if (options.LeaseDuration <= TimeSpan.Zero)
        {
            failures.Add("Rask:Jobs:LeaseDuration must be positive.");
        }
        else if (options.LeaseDuration <= options.PollInterval)
        {
            // A lease that expires within one poll guarantees every job is stolen mid-flight by the next
            // instance to look — strictly worse than no lease at all, so it is refused rather than warned about.
            failures.Add(
                $"Rask:Jobs:LeaseDuration must be longer than PollInterval ({options.PollInterval}), "
                + "or every claimed job is stolen before it finishes.");
        }
    }

    private static void CheckRetries(JobsOptions options, List<string> failures)
    {
        if (options.MaxAttempts < 1)
        {
            failures.Add("Rask:Jobs:MaxAttempts must be at least 1.");
        }

        if (options.BaseRetryDelay < TimeSpan.Zero)
        {
            failures.Add("Rask:Jobs:BaseRetryDelay cannot be negative.");
        }

        if (options.MaxRetryDelay < options.BaseRetryDelay)
        {
            failures.Add("Rask:Jobs:MaxRetryDelay cannot be less than BaseRetryDelay.");
        }
    }

    // A key under Rask:Jobs that is neither a setting nor a scheduled job's name would do nothing, quietly — the typo
    // that leaves a job on its old schedule, or a setting that never applies. Refused, naming the key.
    private static void CheckSchedules(JobsOptions options, List<string> failures)
    {
        var scheduled = JobSchedules.Declared.Select(static j => j.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, settings) in options.Schedules)
        {
            if (!scheduled.Contains(name))
            {
                failures.Add(
                    $"Rask:Jobs:{name} is neither a setting of Rask:Jobs nor a scheduled job. The scheduled jobs are: "
                    + $"{(scheduled.Count == 0 ? "none" : string.Join(", ", scheduled.Order(StringComparer.Ordinal)))} — a job "
                    + "is scheduled by [Every(…)], [Daily(…)], [Weekly(…)] or [Monthly(…)] on its type.");
            }
            else if (settings.Every is { } every && every <= TimeSpan.Zero)
            {
                failures.Add($"Rask:Jobs:{name}:Every must be positive.");
            }
        }
    }

    // A limit of zero or less would stop every job of its type the moment it starts: refused, naming the key that says it.
    private static void CheckLimits(JobsOptions options, List<string> failures)
    {
        if (options.StopAfter != Timeout.InfiniteTimeSpan && options.StopAfter <= TimeSpan.Zero)
        {
            failures.Add("Rask:Jobs:StopAfter must be positive, or left unset for no time limit.");
        }

        foreach (var (type, rule) in options.ConfiguredLimits)
        {
            if (rule.After is { } after && after <= TimeSpan.Zero)
            {
                failures.Add($"Rask:Jobs:Limit:{type}:After must be positive.");
            }

            if (rule.IdleFor is { } idle && idle <= TimeSpan.Zero)
            {
                failures.Add($"Rask:Jobs:Limit:{type}:IdleFor must be positive.");
            }
        }
    }

    /// <summary>
    /// The upper bound is not pedantry: <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/> throws above
    /// <see cref="int.MaxValue"/> milliseconds, and it would throw from the shutdown path — the worst place to find
    /// out. Each battery carries its own copy; they are independent packages that must not reference each other.
    /// </summary>
    private static void CheckShutdownGracePeriod(TimeSpan value, List<string> failures)
    {
        if (value == Timeout.InfiniteTimeSpan)
        {
            return; // the default: cancelled only when the host's shutdown budget ends
        }

        if (value < TimeSpan.Zero)
        {
            failures.Add("Rask:Jobs:ShutdownGracePeriod cannot be negative (Zero cancels immediately).");
        }
        else if (value.TotalMilliseconds > int.MaxValue)
        {
            failures.Add($"Rask:Jobs:ShutdownGracePeriod must be at most {TimeSpan.FromMilliseconds(int.MaxValue)}.");
        }
    }
}
