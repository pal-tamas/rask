using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Jobs;

/// <summary>
///     A job somebody waits for: they see how far it is, get its answer or stop it. And jobs of one customer, device or mailbox take turns
///     in a lane of their own.
/// </summary>
/// <remarks>
///     <para>
///         Pressed on the page, the job runs behind the device's other work and the handler gets the answer. <c>.Shown("…")</c> tells
///         whoever started it how it goes: every step is a <c>WorkReported</c> event, which a page may hear and draw.
///     </para>
///     <list type="table">
///         <listheader><term>In the handler</term><description>The person sees</description></listheader>
///         <item><term><c>Jobs.Report(done, of)</c></term><description>how much is done; call it as often as you like, only the latest is kept</description></item>
///         <item><term><c>Jobs.Warn("No new rows")</c></term><description>it is done, with something to look at</description></item>
///         <item><term><c>Jobs.Fail("The file has no header")</c></term><description>it failed for good, and why; it is not tried again</description></item>
///         <item><term><c>Jobs.Note("1,200 rows kept")</c></term><description>a line under what is done</description></item>
///         <item><term>an exception</term><description>that it failed, never why: the reason is on the dashboard</description></item>
///     </list>
///     <para><b>A lane</b></para>
///     <para>
///         Jobs of one lane run one at a time in the order they are due, on every instance of the app together; other lanes run beside them.
///         A lane is a name, nothing to set up. <c>.InTenantLane("loads")</c> is one for each tenant.
///         <c>.UnlessWaiting()</c> writes no second copy of work that nobody has begun, and answers <c>false</c>.
///     </para>
///     <para><b>Stopping, and limits</b></para>
///     <para>
///         <c>Jobs.Stop(id)</c>, or a limit set in <c>app.Configure</c>, cancels the job's <c>Current.Cancellation</c>: pass it on to
///         everything you await. A stopped job gives its lane back and is not tried again. <c>Jobs.Stop</c> asks nobody's rights; put it
///         behind the page's own. No job has a limit unless you give it one, by type here or as <c>Rask:Jobs:Limit:AskPrinter:After</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Waiting for a job of the lane you run in, or inside <c>Db.Transaction</c>: it could never begin, so <c>Jobs.Run</c> throws.
///         Enqueue it there. And when the person leaves, the wait ends but the job goes on.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed record AskPrinter(string Printer) : IJob<int>;
///
/// public sealed class AskPrinterHandler : IJobHandler<AskPrinter, int>
/// {
///     public async Task<int> Handle(AskPrinter job)
///     {
///         for (var tray = 1; tray <= 4; tray++)
///         {
///             Jobs.Report(tray, 4);
///             await Task.Delay(1.Second, Current.Cancellation);
///         }
///
///         return 4;
///     }
/// }
///
/// public sealed partial class PrinterPage : Component
/// {
///     private int? _trays;
///
///     protected override Component? Render() =>
///         [Button.OnClick(Ask)["Ask the printer"], _trays is { } count ? P[$"{count} trays"] : null];
///
///     private async Task Ask() =>
///         _trays = await Jobs.Run(new AskPrinter("office")).InLane("office").Shown("Asking the printer").Within(2.Minutes);
/// }
///
/// public static class PrinterLimits
/// {
///     public static void Set(RaskApp app) =>
///         app.Configure(c => c.Jobs.Limit<AskPrinter>().After(30.Minutes).IdleFor(5.Minutes));
/// }
///     ]]></code>
///     <para>What runs and what waits in a lane:</para>
///     <code><![CDATA[
/// var lane = await Jobs.Lane("mailbox-1");
/// if (lane.Running is { } running)
/// {
///     await Jobs.Stop(running.Id);
/// }
///
/// Console.WriteLine($"{lane.Waiting.Count} waiting");
///     ]]></code>
/// </example>
/// <page address="job-progress" title="Jobs somebody waits for" group="Backend services" order="2" steps="none" members="Jobs Enqueuing" search="Job progress, results and cancellation in .NET" />
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0049:Type name should not match containing namespace", Justification = "The namespace is the package's name and the type its front door (owner, 2026-12-03); a call site imports one and calls the other.")]
public static class Jobs
{
    /// <summary>Runs <paramref name="job" /> in the background, as soon as the processor next polls.</summary>
    public static Enqueuing Enqueue(IJob job, CancellationToken cancellationToken = default) =>
        new(null, job, null, null, null, cancellationToken);

    /// <summary>
    ///     Runs every one of <paramref name="jobs" /> in the background, written together — all of them or, when the write
    ///     fails, none: <c>var queued = await Jobs.Enqueue(files.Select(f =&gt; new ImportFile(f.Id))).Shown(j =&gt; $"Import of {j.Name}");</c>.
    ///     The rows share one batch (<see cref="WorkReported.Batch" />). Awaiting it answers how many rows were written.
    ///     Inside <c>Db.Transaction</c> it commits with the work.
    /// </summary>
    /// <typeparam name="TJob">The kind of job.</typeparam>
    public static Enqueuing<TJob> Enqueue<TJob>(IEnumerable<TJob> jobs, CancellationToken cancellationToken = default)
        where TJob : IJob =>
        new(null, jobs, cancellationToken);

    /// <summary>
    ///     Runs <paramref name="job" /> as a job and waits for its answer:
    ///     <c>var done = await Jobs.Run(new AtPrinter(printer.Id)).InLane(printer.Id);</c>. Stored and run like any job — in its
    ///     lane, one at a time with that lane's other jobs on every host — and tried once: a failure throws
    ///     <see cref="JobFailedException" /> here. Cancelling the wait, or <c>.Within(…)</c> running out, stops the waiting,
    ///     never the job.
    /// </summary>
    public static RunningJob<TResult> Run<TResult>(IJob<TResult> job, CancellationToken cancellationToken = default) =>
        new(null, job, null, null, cancellationToken);

    /// <summary>
    ///     Runs <paramref name="job" /> as a job and waits until it has run: <c>await Jobs.Run(new Calibrate(printer.Id)).InLane(printer.Id);</c>.
    ///     As <see cref="Run{TResult}" />, for a job whose handler answers nothing.
    /// </summary>
    public static RunningJob Run(IJob job, CancellationToken cancellationToken = default) =>
        new(null, job, null, null, cancellationToken);

    /// <summary>
    ///     Stops the job with this row id — the <see cref="LaneJob.Id" /> a lane's view shows, the row the dashboard lists:
    ///     <c>await Jobs.Stop(lane.Running!.Id)</c>. A running job's <c>Current.Cancellation</c> is cancelled, on whichever host
    ///     runs it, and it ends stopped (<see cref="JobStop.Asked" />); a waiting job never runs. Stopped is not failed: it is not
    ///     tried again. By id, never "whatever runs in the lane now", so a click that lands as one job ends never stops the next.
    ///     It checks no rights and sees every tenant's jobs: who may stop a job is the app's to decide, at the button.
    /// </summary>
    /// <returns><see langword="false" /> when the job is done already, stopped already, or does not exist.</returns>
    public static Task<bool> Stop(Guid id, CancellationToken cancellationToken = default) =>
        Resolve().Stop(id, Ambient.Or(cancellationToken));

    /// <summary>
    ///     Inside a job's handler: why this job was stopped, or null while it runs on. Null outside a job. For a handler that
    ///     says why on its own board: <c>catch (Exception) when (Jobs.Stopped is { } why) { … throw; }</c>.
    /// </summary>
    public static JobStop? Stopped => JobInFlight.Run?.Stopped;

    /// <summary>
    ///     Inside a job's handler: says how it gets on — <c>Jobs.Report($"{kept} of {total} rows")</c>. Every report is progress,
    ///     so it restarts the clock of <c>c.Jobs.Limit&lt;TJob&gt;().IdleFor(…)</c>. Kept in memory, on the host running the job.
    ///     Outside a job it does nothing.
    /// </summary>
    /// <param name="progress">What the job has done so far, in words for a person.</param>
    /// <remarks>
    ///     Its row keeps the latest, written at most once a poll — what <see cref="LaneJob.Progress" /> reads. A job enqueued
    ///     <c>.Shown(…)</c> shows it to its enqueuer under a bar that moves without an end; <see cref="Report(int, int, string?)" />
    ///     gives the bar one.
    /// </remarks>
    public static void Report(string progress) => JobInFlight.Run?.Report(JobNotice.Cut(progress), done: null, of: null);

    /// <summary>
    ///     Inside a job's handler: says how far along it is — <c>Jobs.Report(kept, total)</c>, or with words beside the count,
    ///     <c>Jobs.Report(kept, total, $"{kept:N0} of {total:N0} rows")</c>. A job enqueued <c>.Shown(…)</c> fills its
    ///     enqueuer's bar to <paramref name="done" /> of <paramref name="of" />.
    /// </summary>
    /// <remarks>
    ///     Call it as often as the work moves: only the latest is kept, it reaches the screen at most about four times a second,
    ///     and the row is written at most once a poll. Every report is progress, as <see cref="Report(string)" /> is. Outside a
    ///     job it does nothing.
    /// </remarks>
    /// <param name="done">How much is done: from 0 to <paramref name="of" />.</param>
    /// <param name="of">How much there is to do.</param>
    /// <param name="progress">What the job has done so far, in words for a person, if a count is not enough.</param>
    public static void Report(int done, int of, string? progress = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(done);
        ArgumentOutOfRangeException.ThrowIfNegative(of);
        JobInFlight.Run?.Report(JobNotice.Cut(progress), done, of);
    }

    /// <summary>
    ///     Inside a job's handler: it ends WARNED — done, with something its starter should look at —
    ///     <c>Jobs.Warn("No new rows in prices.csv")</c>. A job enqueued <c>.Shown(…)</c> shows an amber badge with
    ///     <paramref name="detail" /> under its title. It still runs on to its end; it is not retried. Outside a job it does nothing.
    /// </summary>
    /// <remarks>The worst outcome said stands: after <see cref="Fail" /> a warning changes nothing.</remarks>
    /// <param name="detail">What to look at, in words for the person who started it — cut at 1,024 characters.</param>
    public static void Warn(string detail) => Conclude(WorkState.Warned, detail);

    /// <summary>
    ///     Inside a job's handler: it ends FAILED FOR GOOD, for a reason it knows — <c>Jobs.Fail("prices.csv has no header row");
    ///     return;</c> — then returns. Unlike a throw it is never tried again and is no dead letter: there is nothing a retry
    ///     would change. A job enqueued <c>.Shown(…)</c> shows Failed with <paramref name="detail" /> under its title, and an
    ///     awaited <c>Jobs.Run(job)</c> throws <see cref="JobFailedException" /> with it. Outside a job it does nothing.
    /// </summary>
    /// <remarks>Anything the handler throws after it is part of the failure: the job is still not retried.</remarks>
    /// <param name="detail">Why, in words for the person who started it — cut at 1,024 characters.</param>
    public static void Fail(string detail) => Conclude(WorkState.Failed, detail);

    /// <summary>
    ///     Inside a job's handler: says one more thing about how it ended, without changing how —
    ///     <c>Jobs.Note($"{kept:N0} rows kept, {skipped:N0} skipped")</c> — shown under its title once it is done. A
    ///     <see cref="Warn" /> or <see cref="Fail" /> says its own words instead. Outside a job it does nothing.
    /// </summary>
    /// <param name="detail">What to say, in words for the person who started it — cut at 1,024 characters.</param>
    public static void Note(string detail) => Conclude(outcome: null, detail);

    private static void Conclude(WorkState? outcome, string detail)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        JobInFlight.Run?.Conclude(outcome, JobNotice.CutDetail(detail.Trim()));
    }

    /// <summary>
    ///     The state of these lanes in one read: <c>var lanes = await Jobs.Lanes(printerIds);</c>. Every lane asked for is in the
    ///     answer — <see cref="JobLane.IsIdle" /> when nothing runs or waits in it.
    /// </summary>
    public static Task<IReadOnlyDictionary<string, JobLane>> Lanes(IEnumerable<string> lanes, CancellationToken cancellationToken = default) =>
        Resolve().Lanes(lanes, Ambient.Or(cancellationToken));

    /// <summary>The state of one lane: what runs in it, and what waits — <c>(await Jobs.Lane(printer.Id)).Running?.Job</c>.</summary>
    public static async Task<JobLane> Lane(string lane, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lane);
        var lanes = await Lanes([lane], cancellationToken).ConfigureAwait(false);
        return lanes[lane];
    }

    /// <summary>
    ///     The name of the tenant-in-flight's lane that <c>.InTenantLane(lane)</c> runs jobs in, for <see cref="Lane" />:
    ///     <c>var loads = await Jobs.Lane(Jobs.TenantLane("loads"));</c>.
    /// </summary>
    /// <param name="lane">Which of the tenant's lanes, or null for its one lane.</param>
    /// <exception cref="InvalidOperationException">No tenant is in flight.</exception>
    public static string TenantLane(string? lane = null) => TenantLanes.Of(lane, "Jobs.TenantLane()");

    /// <summary>
    ///     Whether Rask.Jobs is registered at all. For an operator surface that renders "off" rather than
    ///     failing — <c>Rask.Dashboard</c> does exactly that. An app should not branch on this: a call with
    ///     nothing registered throws and names the registration that fixes it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<IJobs>() is not null;

    /// <summary>What <c>Jobs.Fake()</c> put in the way of the real queue, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<IJobs?> Faked = new();

    internal static IJobs Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<IJobs>("Jobs", "Program.cs says c.Data.Off()", "AddRaskJobs<AppDbContext>()");
    }
}
