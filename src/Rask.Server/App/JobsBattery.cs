using System.Runtime.CompilerServices;
using Rask.Jobs;

namespace Rask;

/// <summary>
///     Limits written straight on the battery: <c>c.Jobs.Limit&lt;AtPump&gt;().After(30.Minutes)</c>, the same steps
///     <see cref="JobsOptions.Limit{TJob}()" /> takes, without a <c>Configure(o =&gt; …)</c> around them. A schedule is not
///     written here: the job carries it (<c>[Every(Minutes = 1)]</c>, <c>[Daily("03:00")]</c>).
/// </summary>
public static class JobsBattery
{
    // The limits a battery has declared, held until the battery is applied: the options they belong to do not exist
    // while Program.cs is still describing the app. Keyed weakly, so a battery nobody holds takes its limits with it.
    private static readonly ConditionalWeakTable<Settings<JobsOptions>, JobsOptions> Declared = new();

    extension(Settings<JobsOptions> jobs)
    {
        /// <summary>
        ///     Says when a running <typeparamref name="TJob" /> stops by itself, in the step that follows:
        ///     <c>c.Jobs.Limit&lt;AtPump&gt;().After(30.Minutes).IdleFor(5.Minutes)</c>.
        /// </summary>
        /// <typeparam name="TJob">The job the limits hold for.</typeparam>
        /// <returns>The limit's steps: <c>.After(…)</c>, <c>.IdleFor(…)</c>.</returns>
        public Limiting<TJob> Limit<TJob>()
            where TJob : IJob => Declared.GetValue(jobs, Stage).Limit<TJob>();
    }

    // One Configure per battery, however many limits it declares: it copies them into the options being applied, part by
    // part, so a limit declared here wins over configuration as one declared inside Configure(o => o.Limit<…>()) does.
    private static JobsOptions Stage(Settings<JobsOptions> jobs)
    {
        var declared = new JobsOptions();
        jobs.Configure(options => options.AdoptLimits(declared));
        return declared;
    }
}
