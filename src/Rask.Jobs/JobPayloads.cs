using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Jobs;

/// <summary>
///     Checks a job before its row is written: its <c>DataAnnotations</c> attributes and any <c>AbstractValidator&lt;TJob&gt;</c>,
///     with the validators the app registered for its requests. An invalid job throws <see cref="UnprocessableContent" /> at
///     <c>Jobs.Enqueue</c> or <c>Jobs.Run</c> — the caller learns now, not when the processor gets to it — and nothing is written.
/// </summary>
/// <remarks>
///     Checked in the work in progress's services, as a request's validators run; outside any work (a hosted service with
///     <c>IJobs</c> injected) in a scope of the app's own. A job nothing validates costs one lookup.
/// </remarks>
internal static class JobPayloads
{
    /// <summary>Checks <paramref name="job" />.</summary>
    /// <param name="job">The job about to be written.</param>
    /// <param name="app">The app's services, for a check made outside any work in progress; null to check only inside one.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="UnprocessableContent">A validator refused the job: its failures, field by field.</exception>
    internal static Task Check(IJob job, IServiceProvider? app, CancellationToken cancellationToken) =>
        Validator(job) is { } validate ? Checked([(job, validate)], app, cancellationToken) : Task.CompletedTask;

    /// <summary>Checks every one of <paramref name="jobs" />: the first refused refuses the batch, so none of it is written.</summary>
    /// <exception cref="UnprocessableContent">A validator refused one of the jobs.</exception>
    internal static Task Check(IEnumerable<IJob> jobs, IServiceProvider? app, CancellationToken cancellationToken)
    {
        List<(IJob, Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>>)>? validated = null;
        foreach (var job in jobs)
        {
            if (Validator(job) is { } validate)
            {
                (validated ??= []).Add((job, validate));
            }
        }

        return validated is null ? Task.CompletedTask : Checked(validated, app, cancellationToken);
    }

    private static Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>>? Validator(IJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return JobRegistry.Find(job.GetType())?.Validate;
    }

    private static async Task Checked(
        List<(IJob Job, Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>> Validate)> jobs,
        IServiceProvider? app,
        CancellationToken cancellationToken)
    {
        // The work in progress's services, or — in a test with a TestDatabase and no host — that database's: where the job's
        // caller is, so a validator that reads (a name already taken) reads what the caller sees.
        if ((Ambient.Needed ?? Ambient.DatabaseServices?.Invoke()) is { } services)
        {
            await Refused(jobs, services, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (app is null)
        {
            return;
        }

        var scope = app.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await Refused(jobs, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task Refused(
        List<(IJob Job, Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>> Validate)> jobs,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        foreach (var (job, validate) in jobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await validate(services, job).ConfigureAwait(false) is { Count: > 0 } errors)
            {
                throw new FieldsRefused(errors);
            }
        }
    }
}
