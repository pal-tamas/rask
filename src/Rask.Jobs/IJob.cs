namespace Rask.Jobs;

/// <summary>
/// A unit of background work. Enqueue it with <c>Jobs.Enqueue(job)</c>; the
/// <see cref="JobProcessor{TContext}"/> runs it later by handing it to its single
/// <see cref="IJobHandler{TJob}"/> — off the request thread, persisted durably, and retried on failure.
/// </summary>
/// <remarks>
///     A job whose handler answers a value is an <see cref="IJob{TResult}"/>, and <c>await Jobs.Run(job)</c> hands it back.
///     Its <c>DataAnnotations</c> attributes and any <c>AbstractValidator&lt;TJob&gt;</c> are checked when it is enqueued or
///     run: an invalid job throws <c>UnprocessableContent</c> at the call, and no row is written.
/// </remarks>
public interface IJob;
