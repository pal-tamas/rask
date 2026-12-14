using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Cqrs;

namespace Rask.Jobs;

/// <summary>
///     Every job type's handler, what each handler's <c>[Authorize]</c> asks of a reader of its work, and every
///     <c>[Job]</c> an aggregate's <c>On</c> declared. Filled at module load by the <c>Rask.Jobs</c> source generator — one
///     <see cref="Handler{TJob, THandler}" /> per <see cref="IJobHandler{TJob}" /> it finds — so the processor runs a job
///     with no dispatcher, no reflection and no assembly scanning.
/// </summary>
/// <remarks>Public only so generated code can reach it; an application does not.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class JobRegistry
{
    private static readonly Lock _lock = new();

    // Rask.Jobs' own jobs, registered directly. Kept apart from the generated groups so a refresh never drops them.
    private static readonly Dictionary<Type, JobRegistration> _manual = [];

    // One entry per contributing assembly, keyed by that assembly's generated class: a hot reload swaps a group wholesale,
    // so a deleted handler leaves the table instead of running on through IL that no longer has it.
    private static readonly List<(object Key, JobRegistration[] Items)> _groups = [];

    // The flattened lookup, rebuilt under the lock and installed in one store: a reader sees the whole old or the whole new.
    private static volatile Dictionary<Type, JobRegistration> _handlers = [];

    private static readonly List<(object Key, (Type Type, RequestAuthorization Declared)[] Items)> _authorizationGroups = [];

    private static volatile Dictionary<Type, RequestAuthorization> _authorization = [];

    // [Job] declarations, by (declaring type, event type).
    private static readonly ConcurrentDictionary<(Type Handler, Type Event), JobRoute> _routes = new();

    /// <summary>The registration of <typeparamref name="THandler" />, the handler of <typeparamref name="TJob" />. Generated.</summary>
    /// <typeparam name="TJob">The job.</typeparam>
    /// <typeparam name="THandler">Its handler, built by the job's scope.</typeparam>
    public static JobRegistration Handler<TJob, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>()
        where TJob : IJob
        where THandler : class, IJobHandler<TJob> =>
        Registered<TJob, THandler>.Registration;

    /// <summary>
    ///     The registration of <typeparamref name="THandler" />, the handler of <typeparamref name="TJob" />, which answers a
    ///     <typeparamref name="TResult" />. Generated.
    /// </summary>
    /// <typeparam name="TJob">The job.</typeparam>
    /// <typeparam name="TResult">What it answers.</typeparam>
    /// <typeparam name="THandler">Its handler, built by the job's scope.</typeparam>
    public static JobRegistration Handler<TJob, TResult, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>()
        where TJob : IJob<TResult>
        where THandler : class, IJobHandler<TJob, TResult> =>
        Answering<TJob, TResult, THandler>.Registration;

    /// <summary>
    ///     Installs <paramref name="handlers" /> as the complete set owned by <paramref name="groupKey" /> — a generated
    ///     class, compared by reference — replacing what that key installed before.
    /// </summary>
    public static void Replace(object groupKey, IEnumerable<JobRegistration> handlers)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(handlers);

        var items = handlers as JobRegistration[] ?? [.. handlers];
        lock (_lock)
        {
            if (ReplaceGroup(_groups, groupKey, items))
            {
                Rebuild();
            }
        }
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as what the job handlers owned by <paramref name="groupKey" /> declared
    ///     with <c>[Authorize]</c>, per job type: who may see a job's work on the bell.
    /// </summary>
    public static void ReplaceAuthorization(object groupKey, IEnumerable<(Type Type, RequestAuthorization Declared)> registrations)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(registrations);

        var items = registrations as (Type Type, RequestAuthorization Declared)[] ?? [.. registrations];
        lock (_lock)
        {
            if (!ReplaceGroup(_authorizationGroups, groupKey, items))
            {
                return;
            }

            var map = new Dictionary<Type, RequestAuthorization>();
            foreach (var (type, declared) in _authorizationGroups.SelectMany(static g => g.Items))
            {
                map[type] = declared;
            }

            _authorization = map;
        }
    }

    /// <summary>Records that <paramref name="handler" />'s <c>On</c> of <paramref name="eventType" /> runs as a job. Generated.</summary>
    /// <param name="handler">The type declaring the <c>On</c>.</param>
    /// <param name="eventType">The event it takes.</param>
    /// <param name="route">What its <see cref="JobAttribute" /> declared.</param>
    public static void DeclareJob(Type handler, Type eventType, JobRoute route)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(eventType);
        ArgumentNullException.ThrowIfNull(route);
        _routes[(handler, eventType)] = route;
    }

    /// <summary>The job route <paramref name="handler" />'s <c>On</c> of <paramref name="eventType" /> declared, or null.</summary>
    /// <param name="handler">The type declaring the <c>On</c>.</param>
    /// <param name="eventType">The event it takes.</param>
    public static JobRoute? JobOf(Type handler, Type eventType)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(eventType);
        return _routes.TryGetValue((handler, eventType), out var route) ? route : null;
    }

    /// <summary>Registers one of Rask.Jobs' own jobs, which runs <paramref name="run" /> rather than a handler class.</summary>
    internal static void Register(Type job, Func<IServiceProvider, IJob, CancellationToken, Task> run)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(run);
        var registration = new JobRegistration(job, handler: null, result: null, Invoked(run), validate: null, addService: null);
        lock (_lock)
        {
            _manual[job] = registration;
            Rebuild();
        }
    }

    /// <summary>The registration of <paramref name="job" />'s handler, or null when none is registered.</summary>
    internal static JobRegistration? Find(Type job) => _handlers.GetValueOrDefault(job);

    /// <summary>The class registered as <paramref name="job" />'s handler, read for the attributes it carries; null for none.</summary>
    internal static Type? HandlerOf(Type job) => Find(job)?.Handler;

    /// <summary>What the handler of <paramref name="job" /> declared with <c>[Authorize]</c>, or null.</summary>
    internal static RequestAuthorization? FindAuthorization(Type job) => _authorization.GetValueOrDefault(job);

    /// <summary>Adds every registered handler to <paramref name="services" />, once each; one already there is kept.</summary>
    internal static void AddHandlers(IServiceCollection services)
    {
        foreach (var registration in _handlers.Values)
        {
            registration.AddService?.Invoke(services);
        }
    }

    /// <summary>
    ///     Runs <paramref name="job" /> through its handler in <paramref name="services" />, and answers what it returned as
    ///     the JSON its row keeps — nothing for a job that answers nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">No handler is registered for the job's type.</exception>
    internal static async Task<string?> Run(IJob job, IServiceProvider services, CancellationToken cancellationToken)
    {
        var registration = Required(job);
        var answer = await Invoked(registration, job, services, cancellationToken).ConfigureAwait(false);
        return registration.Result is { } result ? JobSerializerRegistry.SerializeResult(answer, result) : null;
    }

    /// <summary>Runs <paramref name="job" /> through its handler in <paramref name="services" />, and answers what it returned.</summary>
    /// <exception cref="InvalidOperationException">No handler is registered for the job's type.</exception>
    internal static Task<object?> Answer(IJob job, IServiceProvider services, CancellationToken cancellationToken) =>
        Invoked(Required(job), job, services, cancellationToken);

    // The job's own token is Current.Cancellation in its handler: a stop, or the end of the host's grace, cancels what it awaits.
    private static async Task<object?> Invoked(
        JobRegistration registration, IJob job, IServiceProvider services, CancellationToken cancellationToken)
    {
        var token = Ambient.Or(cancellationToken);
        using var cancellation = Ambient.Enter(token);
        return await registration.Invoke(services, job, token).ConfigureAwait(false);
    }

    private static JobRegistration Required(IJob job) =>
        Find(job.GetType()) ?? throw new InvalidOperationException(
            $"No handler is registered for the job '{job.GetType()}'. Write one IJobHandler<{job.GetType().Name}> for it, in an "
            + "assembly the app loads — the build registers it.");

    private static Func<IServiceProvider, IJob, CancellationToken, Task<object?>> Invoked(Func<IServiceProvider, IJob, CancellationToken, Task> run) =>
        async (services, job, cancellationToken) =>
        {
            await run(services, job, cancellationToken).ConfigureAwait(false);
            return null;
        };

    // The handler the app registered for the job, else the generated one built in the job's scope: a job runs even where
    // nothing added the handlers to the container (a hand-wired host, a test's own database).
    private static TService Resolve<TService, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        IServiceProvider services)
        where TService : class
        where THandler : class, TService =>
        services.GetService<TService>() ?? ActivatorUtilities.CreateInstance<THandler>(services);

    // Every validator registered for the job — its DataAnnotations, any AbstractValidator<TJob> — run, and all their
    // failures kept: a caller fixing a job wants the whole list.
    private static async ValueTask<List<RequestValidationError>?> Validated<TJob>(IServiceProvider services, IJob job)
        where TJob : IJob
    {
        List<RequestValidationError>? errors = null;
        foreach (var validator in services.GetServices<IRequestValidator<TJob>>())
        {
            var found = await validator.Validate((TJob)job).ConfigureAwait(false);
            if (found is { Count: > 0 })
            {
                (errors ??= []).AddRange(found);
            }
        }

        return errors;
    }

    // Caller holds _lock. False when the group's contribution is unchanged, so an unrelated hot reload — which re-runs every
    // RefreshAll() — rebuilds nothing. A registration is one instance per closed handler type, so an unchanged set compares equal.
    private static bool ReplaceGroup<T>(List<(object Key, T[] Items)> groups, object groupKey, T[] items)
    {
        for (var i = 0; i < groups.Count; i++)
        {
            if (!ReferenceEquals(groups[i].Key, groupKey))
            {
                continue;
            }

            if (groups[i].Items.AsSpan().SequenceEqual(items))
            {
                return false;
            }

            groups[i] = (groupKey, items);
            return true;
        }

        groups.Add((groupKey, items));
        return true;
    }

    // Caller holds _lock. Rask's own registrations are applied last, so a generated refresh never clobbers one.
    private static void Rebuild()
    {
        var map = new Dictionary<Type, JobRegistration>();
        foreach (var registration in _groups.SelectMany(static g => g.Items))
        {
            map[registration.Job] = registration;
        }

        foreach (var (job, registration) in _manual)
        {
            map[job] = registration;
        }

        _handlers = map;
    }

#pragma warning disable S2743 // one registration per closed handler type is the point: an unchanged refresh compares equal
    private static class Registered<TJob, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>
        where TJob : IJob
        where THandler : class, IJobHandler<TJob>
    {
        public static readonly JobRegistration Registration = new(
            typeof(TJob),
            typeof(THandler),
            result: null,
            static async (services, job, _) =>
            {
                await Resolve<IJobHandler<TJob>, THandler>(services).Handle((TJob)job).ConfigureAwait(false);
                return null;
            },
            Validated<TJob>,
            static services => services.TryAddTransient<IJobHandler<TJob>, THandler>());
    }

    private static class Answering<TJob, TResult, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>
        where TJob : IJob<TResult>
        where THandler : class, IJobHandler<TJob, TResult>
    {
        public static readonly JobRegistration Registration = new(
            typeof(TJob),
            typeof(THandler),
            typeof(TResult),
            static async (services, job, _) =>
                await Resolve<IJobHandler<TJob, TResult>, THandler>(services).Handle((TJob)job).ConfigureAwait(false),
            Validated<TJob>,
            static services => services.TryAddTransient<IJobHandler<TJob, TResult>, THandler>());
    }
#pragma warning restore S2743
}
