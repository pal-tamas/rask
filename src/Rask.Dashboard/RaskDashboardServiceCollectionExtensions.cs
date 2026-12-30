using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Rask.Core.Routing;
using Rask.Dashboard.Logging;
using Rask.Dashboard.Panels;
using Rask.Hosting.Shared;

namespace Rask.Dashboard;

/// <summary>
///     An operator's page at <c>/_rask</c> over the queues, mail, cache, files and log of the app, read straight from the app's
///     own database: no exporter, no second datastore, no agent. A <c>RaskApp</c> has it on, for the administrator.
/// </summary>
/// <remarks>
///     <para>
///         Every battery keeps its state in a table of your database, so the dashboard only reads them. A panel appears when its
///         battery is registered and its table is in the model. A host wired by hand calls
///         <c>services.AddRaskDashboard&lt;AppDb&gt;()</c> after the batteries and defines who may use it; a browser app's host
///         mounts it with <c>app.MapRask&lt;RaskDashboardShell&gt;("/_rask/{**path}")</c> before <c>app.MapRaskSpa()</c>. The
///         dashboard is its own application: it changes nothing of yours.
///     </para>
///     <list type="table">
///         <listheader><term>Panel</term><description>Answers</description></listheader>
///         <item><term>Overview</term><description>Is anything wrong? A card for each queue and a banner when a dead letter
///             exists</description></item>
///         <item><term>Queues: outbox, jobs, mail</term><description>Due, delayed, failed and processed; a row opens to its last
///             error and stored payload</description></item>
///         <item><term>Events</term><description>Every event the app hears, who raises it, and the waiting, retrying and dead
///             rows of a durable one</description></item>
///         <item><term>Cache, Storage</term><description>Keys, sizes and expiry; files and bytes held, by provider</description></item>
///         <item><term>Logs</term><description>A live tail, and a searchable history when
///             <see href="https://rask.sh/docs/guides/logging/">the log is kept</see></description></item>
///         <item><term>System</term><description>The SQLite settings, the database size, the recurring jobs and when each last
///             ran, and the backup card</description></item>
///     </list>
///     <para>
///         Failed is the number that matters. Delivery is at least once with backoff, so a queue that retries itself to death
///         still shows a healthy processed count: failed above zero is the alert.
///     </para>
///     <para><b>Who may open it</b></para>
///     <para>
///         It shows job payloads, stored mail bodies, log lines and file names: treat <c>/_rask</c> as a view of your database.
///         Every page carries the policy <c>RaskDashboardPolicies.Access</c>. A <c>RaskApp</c> with accounts defines it as the
///         <c>admin</c> role, which the first account to register holds; a definition of your own, from any role or claim, wins.
///         Without one it is open in Development with a warning, and denied to everyone elsewhere. <c>Rask:Ops:AllowAnonymousAccess</c>
///         is honoured in Development only.
///     </para>
///     <para><b>What it may do</b></para>
///     <para>
///         <c>Rask:Ops:Actions</c> chooses the tiers, <c>Safe</c> by default; a button of a tier that is off is hidden. The
///         other settings are the table on this page.
///     </para>
///     <list type="table">
///         <listheader><term>Tier</term><description>Actions</description></listheader>
///         <item><term><c>Safe</c></term><description>retry a dead letter or all of them; purge processed rows older than a cutoff
///             (never outstanding work or dead letters); evict one cache key; take a snapshot now</description></item>
///         <item><term><c>Destructive</c></term><description>delete an outstanding row; cancel a pending job; flush the whole
///             cache; run a recurring job now</description></item>
///     </list>
///     <para>
///         The Logs tail keeps <c>LogBufferSize</c> entries in memory, from <c>LogMinimumLevel</c> up, after your
///         <c>Logging:LogLevel</c> filter. Lines can hold secrets, which is one more reason the policy fails closed. Panels
///         re-read every <c>RefreshInterval</c> and stop after <c>MaxPollDuration</c> with a Resume button: every open tab
///         competes with the processors for SQLite's write lock, so do not leave one on a wall display.
///     </para>
///     <para>
///         The backup card is hidden until the app says what its backup is. Register an <c>IDashboardBackupProbe</c> and take
///         <c>LitestreamStatus</c> and <c>ISqliteSnapshotStore</c> as optional parameters, as below.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Defining the policy with a role the visitor does not hold. Development is open, so everything looks fine until the
///         deployed app answers <c>403</c>. Open <c>/_rask</c> once on the deployed app as the administrator and as somebody else.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Dashboard;
/// using Rask.Dashboard.Panels;
/// using Rask.SQLite.Litestream;
/// using Rask.SQLite.Snapshots;
///
/// // What the System panel shows as the backup card.
/// public sealed class BackupProbe(
///     LitestreamStatus? litestream = null, ISqliteSnapshotStore? snapshots = null) : IDashboardBackupProbe
/// {
///     public Task<BackupReplicationInfo?> Replication(CancellationToken ct)
///     {
///         var s = litestream?.Current;
///         return Task.FromResult(
///             s is null ? null : new BackupReplicationInfo(s.IsReplicating, s.LastStartedAt, s.RestartCount, s.LastError));
///     }
///
///     public async Task<IReadOnlyList<BackupSnapshotInfo>> Snapshots(CancellationToken ct) =>
///         snapshots is null
///             ? []
///             : [.. (await snapshots.List(ct)).Select(s => new BackupSnapshotInfo(s.Name, s.SizeBytes, s.CreatedAt))];
/// }
///
/// public static class DashboardWiring
/// {
///     public static void Add(IServiceCollection services)
///     {
///         services.AddSingleton<IDashboardBackupProbe, BackupProbe>();
///         services.AddAuthorization(o => o.AddPolicy(RaskDashboardPolicies.Access, p => p.RequireRole("operations")));
///     }
/// }
///     ]]></code>
///     <code lang="json"><![CDATA[
/// { "Rask": { "Ops": { "Actions": "All", "RefreshInterval": "00:00:05", "PageSize": 50 } } }
///     ]]></code>
/// </example>
/// <page address="dashboard" title="The operator dashboard" group="Deploy &amp; operate" order="13" steps="none" search="Operator dashboard for queues, mail, cache and logs" description="An operator's page over your own database: queues, dead letters, mail, cache, files and logs, who may open it, and what its actions may do." />
public static class RaskDashboardServiceCollectionExtensions
{
    /// <summary>
    ///     Where the console is served. Fixed, not configurable: "the console is at /_rask" is meant to be
    ///     something you know rather than something you look up, and it has to agree with the
    ///     <c>[Route("_rask")]</c> on <c>DashboardLayout</c> that the pages themselves are registered under.
    /// </summary>
    internal const string DashboardPattern = "/_rask/{**path}";

    /// <summary>
    /// Mounts the operator dashboard at <c>/_rask</c>, reading the battery tables owned by
    /// <typeparamref name="TContext"/>. Call it after the <c>AddRaskX&lt;TContext&gt;()</c> registrations —
    /// a panel appears only when its battery is both registered and mapped in the model, so an app with
    /// only jobs gets only the jobs panel.
    /// <para>
    /// Access is gated on the <see cref="RaskDashboardPolicies.Access"/> policy. Define it yourself, or get
    /// the fail-closed default: permissive in Development, deny-all in every other environment. Calling
    /// this does not open anything by accident.
    /// </para>
    /// <para>
    /// <see cref="OpsOptions"/> reads the <c>Rask:Ops</c> configuration section first and then
    /// <paramref name="configure"/>, so code wins. Neither can open the console outside Development:
    /// <see cref="OpsOptions.AllowAnonymousAccess"/> is ignored there, with a warning at startup, so an
    /// environment variable cannot publish the operator's view of the app.
    /// </para>
    /// </summary>
    /// <typeparam name="TContext">The application <see cref="DbContext"/> that owns the battery tables.</typeparam>
    public static IServiceCollection AddRaskDashboard<TContext>(
        this IServiceCollection services,
        Action<OpsOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRaskOptions<OpsOptions>("Rask:Ops", static (section, o) => section.Bind(o),
            configure, validate: null);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<OpsOptions>, OpsOptionsValidator>());
        services.TryAddSingleton(Clock.TimeProvider); // Rask's clock, so Clock.Fake moves this battery's time too

        // The console is its OWN application, not a set of pages inside the host's. RouteRegistry is
        // process-wide, so referencing this package used to be enough to put these pages in the host
        // app's table -- which meant the host's root rendered them, inside the host's document. Sharing
        // a document is not cosmetic: the console's stylesheet then applied to the host's own pages, and
        // the host's [NotFound] answered a mistyped console URL.
        //
        // TryAddEnumerable keyed on the implementation instance would not dedupe, so a repeated
        // AddRaskDashboard call is guarded by looking for THIS console's mount. Only this one: the guard
        // used to skip on any RaskMountedApp at all, so a second application mounted first — another
        // package's own console — silently took the dashboard off the host with nothing reporting it.
        //
        // Keyed descriptors are skipped before ImplementationInstance is read, because that property THROWS
        // on a keyed descriptor — a host that registered some keyed mount would otherwise fail to start here.
        if (!services.Any(d => d.ServiceType == typeof(RaskMountedApp)
                               && !d.IsKeyedService
                               && d.ImplementationInstance is RaskMountedApp { Root: var root }
                               && root == typeof(RaskDashboardShell)))
        {
            services.AddSingleton(new RaskMountedApp(
                typeof(RaskDashboardShell),
                DashboardPattern,
                typeof(RaskDashboardShell).Assembly));
        }
        services.TryAddSingleton<DashboardSecurityState>();
        services.TryAddSingleton<DashboardLogBuffer>();

        // Registered as a logging provider rather than a bespoke channel, so the log panel sees exactly
        // what every other sink sees. TryAddEnumerable keys on the implementation type, so a repeated
        // AddRaskDashboard call doesn't double-capture every entry. Registered whether or not capture is on:
        // Rask:Ops:CaptureLogs is not readable until the options are built, so the provider reads it
        // and hands out a logger that drops everything when it is off.
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<ILoggerProvider, DashboardLoggerProvider>());

        // One adapter per battery. Each decides at request time whether it has anything to show, so the
        // registration stays unconditional and the app's own wiring is the single source of truth.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IQueuePanel, JobsQueuePanel<TContext>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IQueuePanel, OutboxQueuePanel<TContext>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IQueuePanel, MailQueuePanel<TContext>>());
        services.AddScoped<ICachePanelReader, CachePanel<TContext>>();
        services.AddScoped<IEventsPanelReader, EventsPanel<TContext>>();
        services.AddScoped<IStoragePanelReader, StoragePanel<TContext>>();
        services.AddScoped<ISystemPanelReader, SystemPanel<TContext>>();

        AddDefaultPolicy(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, AnonymousAccessNotice>());
        return services;
    }

    // PostConfigure runs after every AddAuthorization(...) delegate the app registered, whatever the order
    // of the AddRaskDashboard call — so this fills a gap rather than overwriting an intent. Taking
    // IHostEnvironment as a dependency is what lets the default differ by environment without the extension
    // method needing it at registration time. The environment alone decides: no setting opens the console
    // outside Development, and AnonymousAccessNotice tells a host that asked for it.
    private static void AddDefaultPolicy(IServiceCollection services)
    {
        // AddAuthorizationCore, not AddAuthorization: the latter lives in the ASP.NET shared framework, which this
        // package names no reference to of its own. The core registration is what supplies the
        // IAuthorizationPolicyProvider and IAuthorizationService that RouteAuthorizationGuard resolves; the
        // host's own AddRask() calls the full AddAuthorization() anyway.
        services.AddAuthorizationCore();
        services.AddOptions<AuthorizationOptions>()
            .PostConfigure<IHostEnvironment, DashboardSecurityState>(
                static (authz, environment, state) =>
                {
                    if (authz.GetPolicy(RaskDashboardPolicies.Access) is not null)
                    {
                        return; // the app said who may operate it — never second-guess that
                    }

                    var open = environment.IsDevelopment();
                    state.UsingFallbackPolicy = true;
                    state.FallbackIsOpen = open;
                    authz.AddPolicy(RaskDashboardPolicies.Access, policy => policy.RequireAssertion(_ => open));
                });
    }
}
