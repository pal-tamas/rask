namespace Rask.Jobs;

/// <summary>
/// Runs one kind of <see cref="IJob"/>. Write one per job type; the build finds it, registers it, and the
/// <see cref="JobProcessor{TContext}"/> hands it every job of that type it takes off the backlog — retrying
/// it on failure, so <see cref="Handle"/> should be safe to run twice.
/// </summary>
/// <remarks>
///     One handler per job type (RASK028). Its <c>[Authorize]</c> decides who sees the job's work on the bell; the job
///     itself runs as the user who enqueued it, with the rights they still hold, and is never refused for them.
/// </remarks>
/// <typeparam name="TJob">The job type.</typeparam>
public interface IJobHandler<in TJob>
    where TJob : IJob
{
    /// <summary>Does the work. Cancelled when the host shuts down — read <c>Current.Cancellation</c> to pass on.</summary>
    Task Handle(TJob job);
}
