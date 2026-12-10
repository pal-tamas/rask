using System.Collections;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Rask.Data;

/// <summary>
///     Stamps who the work in flight runs as on every log line it writes: a log scope <c>actor=system</c> for the
///     system's work (<c>Current.IsSystem</c>), <c>actor=&lt;user name&gt;</c> for a user's.
/// </summary>
/// <remarks>
///     A scope, so it reaches every logging provider that keeps scopes — Rask's log store, the console's
///     <c>IncludeScopes</c>, an OpenTelemetry exporter — and every line the work writes, the app's own included.
///     Opened where the work starts: a tenant's step of a walk over the tenants, a data step, a job, a durable event
///     handler, a request.
/// </remarks>
internal static class WorkActor
{
    /// <summary>The scope's key.</summary>
    internal const string Key = "actor";

    /// <summary>What the system's work is stamped as.</summary>
    internal const string System = "system";

    /// <summary>
    ///     Who the work in flight runs as: <see cref="System" /> for the system's work, the signed-in user's name (or
    ///     id, for a principal with no name) for a user's, null for nobody's — an anonymous request.
    /// </summary>
    internal static string? Name
    {
        get
        {
            if (SystemWork.IsRunning)
            {
                return System;
            }

            return Current.Principal?.Identity?.Name is { Length: > 0 } name
                ? name
                : CurrentUser.Id?.ToString("D", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Opens the scope on the logging of the work in flight — its scope's, its app's, the test's database's.</summary>
    internal static IDisposable? Stamp() =>
        Stamp(Db.ScopeServices ?? Ambient.Services ?? Ambient.DatabaseServices?.Invoke());

    /// <summary>Opens the scope on <paramref name="services" />' logging, or nothing where there is none or nobody.</summary>
    internal static IDisposable? Stamp(IServiceProvider? services) =>
        Stamp(services?.GetService<ILoggerFactory>()?.CreateLogger("Rask"));

    /// <summary>Opens the scope on <paramref name="logger" />, or nothing where there is none or nobody.</summary>
    internal static IDisposable? Stamp(ILogger? logger) =>
        logger is not null && Name is { } name ? logger.BeginScope(new Scope(name)) : null;

    /// <summary>One pair, <c>actor</c>, read as structured state by a provider and as <c>actor=…</c> as text.</summary>
    private sealed class Scope(string name) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        public int Count => 1;

        public KeyValuePair<string, object?> this[int index] =>
            index == 0 ? new(Key, name) : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => $"{Key}={name}";
    }
}
