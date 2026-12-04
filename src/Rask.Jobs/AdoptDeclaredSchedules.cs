using Microsoft.Extensions.Options;

namespace Rask.Background;

/// <summary>
///     Puts every job a <see cref="ScheduleAttribute" /> scheduled on the options' recurring schedule, under its
///     <c>Rask:Jobs:&lt;JobName&gt;</c> settings, once those are bound — so the validator that runs next sees a setting that
///     names no scheduled job, and the start fails naming its key.
/// </summary>
internal sealed class AdoptDeclaredSchedules : IPostConfigureOptions<JobsOptions>
{
    public void PostConfigure(string? name, JobsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        foreach (var declared in JobSchedules.Declared)
        {
            options.Schedules.TryGetValue(declared.Name, out var settings);
            if (JobSchedules.Under(declared, settings) is { } job)
            {
                options.Adopt(job);
            }
        }
    }
}
