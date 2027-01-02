namespace Rask.Jobs;

/// <summary>
///     A job whose handler answers a <typeparamref name="TResult"/>:
///     <c>var done = await Jobs.Run(new AtPrinter(printer.Id)).InLane(printer.Id);</c>. Its handler is an
///     <see cref="IJobHandler{TJob, TResult}"/>. Run (<c>Jobs.Run</c>), the caller awaits the answer; enqueued
///     (<c>Jobs.Enqueue</c>), it runs like any job and the answer is kept on its row.
/// </summary>
/// <typeparam name="TResult">What the job's handler answers.</typeparam>
#pragma warning disable S2326 // TResult is a phantom: Jobs.Run infers the answer's type from it, and the handler's Handle is typed by it
public interface IJob<out TResult> : IJob;
#pragma warning restore S2326
