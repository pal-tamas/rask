using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Jobs;

/// <summary>
///     One job type's handler, as the build registered it: how to run a job of that type, how to check its payload, and the
///     handler's DI registration. Made by <see cref="JobRegistry.Handler{TJob, THandler}" />; you do not make one.
/// </summary>
/// <remarks>Public only so generated code can hand it to <see cref="JobRegistry.Replace" />; an application does not.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class JobRegistration
{
    internal JobRegistration(
        Type job,
        Type? handler,
        Type? result,
        Func<IServiceProvider, IJob, CancellationToken, Task<object?>> invoke,
        Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>>? validate,
        Action<IServiceCollection>? addService)
    {
        Job = job;
        Handler = handler;
        Result = result;
        Invoke = invoke;
        Validate = validate;
        AddService = addService;
    }

    /// <summary>The job type.</summary>
    internal Type Job { get; }

    /// <summary>The class that handles it — read for the attributes a handler carries; null for Rask's own jobs.</summary>
    internal Type? Handler { get; }

    /// <summary>What the handler answers; null for a job that answers nothing.</summary>
    internal Type? Result { get; }

    /// <summary>Runs one job in a scope, and answers what its handler returned.</summary>
    internal Func<IServiceProvider, IJob, CancellationToken, Task<object?>> Invoke { get; }

    /// <summary>Every failure the job's validators find, or null when it is valid; null for a job nothing validates.</summary>
    internal Func<IServiceProvider, IJob, ValueTask<List<RequestValidationError>?>>? Validate { get; }

    /// <summary>Adds the handler to a service collection; null for a job with no handler class.</summary>
    internal Action<IServiceCollection>? AddService { get; }
}
