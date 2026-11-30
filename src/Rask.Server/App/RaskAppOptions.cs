using Rask.Api;
using Rask.Auth;
using Rask.Background;
using Rask.Caching;
using Rask.Core.Browser;
using Rask.Core.Live;
using Rask.Logging;
using Rask.Mailing;
using Rask.Outbox;
using Rask.Server;
using Rask.SQLite.Snapshots;
using Rask.Storage;
using Rask.WebPush;

namespace Rask;

/// <summary>
/// How this app differs from a default one.
/// </summary>
/// <remarks>
/// Every battery this package brings is <b>on</b>, so an app that configures nothing is a complete app
/// with all of them running. What is written here is only the exceptions: the ones this app does without,
/// and the ones it wants configured differently.
/// <example>
/// <code>
/// app.Configure(c =>
/// {
///     c.Mail.Configure(o => o.From = "no-reply@example.com");
///     c.Snapshots.Configure(o => o.Retain = 7);              // a week of snapshots
/// });
/// </code>
/// </example>
/// </remarks>
public sealed class RaskAppOptions
{
    /// <summary>The database and Rask.Data's EF Core interceptors. Every battery below it depends on this.</summary>
    /// <remarks>
    /// <c>Rask:Database:Provider</c> picks the database — <c>sqlite</c> (the default), <c>postgres</c> or
    /// <c>sqlserver</c> — at <c>Rask:ConnectionStrings:App</c>. An app with its own context registers it with
    /// <c>UseRaskDatabase(sp)</c> so the same setting picks its provider. A database whose schema predates the app's
    /// migrations is taken over with <c>c.Data.OwnsSchema(s =&gt; s.TakesOverFrom("Init").WhenTable("Users"))</c>.
    /// </remarks>
    public DataBattery Data { get; } = new();

    /// <summary>The source-generated CQRS mediator, and the query cache that rides with it.</summary>
    public Battery Cqrs { get; } = new();

    /// <summary>
    /// Accounts, and the flows every app needs: register, sign in, sign out, confirm an address
    /// and reset a password.
    /// </summary>
    /// <remarks>
    /// On by default, which is the point — a scaffolded app can sign somebody in without a line of auth
    /// code. The account is the app's own <c>User</c> aggregate, with PBKDF2 or bcrypt password hashing, a
    /// revocable session row per signed-in device and sign-in throttling; the same
    /// <c>IAuth</c> and <c>IUserProvider</c> mean the same thing on the Server host and in WebAssembly. The first account to register becomes the administrator.
    /// <para>
    /// Confirmation and reset links go out through the <see cref="Mail" /> battery. Requiring a
    /// confirmed address before sign-in is off by default — see <c>AuthOptions.RequireConfirmedEmail</c>
    /// for why a freshly scaffolded app must not start with that gate closed.
    /// </para>
    /// <para>
    /// Always registered, and quiet when the app declares no <c>User : Authenticatable</c>: no tables, no sign-in
    /// endpoints or pages, nothing said at start. Declaring the user type is what turns accounts on, so there is no
    /// switch; an app with one that wants none of it deletes the type.
    /// </para>
    /// </remarks>
    public Settings<AuthOptions> Auth { get; } = new();

    /// <summary>
    ///     Validation, in forms and on dispatched requests: a model's
    ///     <c>System.ComponentModel.DataAnnotations</c> attributes and any
    ///     <c>AbstractValidator&lt;T&gt;</c> you wrote, both applied with nothing declared.
    ///     <para>
    ///         Turning it off stops both. A single form opts out on its own with
    ///         <c>Form.Model(m).AutoValidate(false)</c>.
    ///     </para>
    /// </summary>
    public Battery Validation { get; } = new();

    /// <summary>
    /// Durable background jobs on the app's own database. Always on while <see cref="Data"/> is — every <c>b.Prune(…)</c>,
    /// Rask's own retention among them, is a recurring job — and configured here: <c>c.Jobs.Run&lt;T&gt;()</c>,
    /// <c>c.Jobs.Configure(o =&gt; …)</c>.
    /// </summary>
    public Settings<JobsOptions> Jobs { get; } = new();

    /// <summary>
    /// Transactional email queued on the app's own database. Always on while <see cref="Data"/> is, and configured here
    /// or under <c>Rask:Mail</c>: <c>c.Mail.Configure(o =&gt; o.From = "hello@example.com")</c>.
    /// </summary>
    /// <remarks>
    /// Without an SMTP server (<c>Rask:Mail:Smtp:Host</c>) the queue still runs and each message is written to
    /// <c>Rask:Mail:PickupDirectory</c> (<c>mail-pickup</c>) as an <c>.eml</c>, or to the log when that is cleared; the
    /// dashboard's system page lists Mail as <b>not configured</b> until a server is set. From defaults to
    /// <c>no-reply@example.com</c>.
    /// </remarks>
    public Settings<MailOptions> Mail { get; } = new();

    /// <summary>
    /// A database-backed cache: the standard <c>IDistributedCache</c> plus a typed <c>ICache</c>. Always on while
    /// <see cref="Data"/> is — it needs nothing but the database — and configured here or under <c>Rask:Cache</c>.
    /// </summary>
    public Settings<CacheOptions> Cache { get; } = new();

    /// <summary>
    /// Uploaded files: bytes on disk or in an S3-compatible or Azure bucket, with a <c>StoredFile</c> row per file on
    /// the app's own database, handed back as public URLs, links that expire, or downloads. See <c>Files</c>.
    /// </summary>
    /// <remarks>
    /// Where the bytes go is configuration — <c>Rask__Storage__Provider</c> and the keys beside it — so moving from the
    /// deploy volume to a bucket changes no code. Always on while <see cref="Data"/> is: its <c>StoredFile</c> table is
    /// always mapped, and an S3 or Azure provider whose keys are not set keeps the files on disk instead of refusing the
    /// start — the dashboard lists Storage as <b>not configured</b> until they are.
    /// </remarks>
    public Settings<StorageOptions> Storage { get; } = new();

    /// <summary>
    /// The transactional outbox every <c>IDurableHandler</c> runs from. Always on while <see cref="Data"/> is — a
    /// handler chooses durability, so there is nothing to turn off — and configured here.
    /// </summary>
    public Settings<OutboxOptions> Outbox { get; } = new();

    /// <summary>
    /// HTTP endpoints: API controllers and minimal APIs, with a typed client generated from them.
    /// </summary>
    /// <remarks>
    /// On like every other battery, and it costs an app with no endpoints nothing but MVC's registration.
    /// What it buys the app that does have one is the part that is easy to get wrong by hand: an
    /// unmatched request under the API prefix answers 404 with a problem document, rather than reaching
    /// the catch-all and rendering the app with a 200 where the caller expected JSON.
    /// </remarks>
    public Battery<ApiOptions> Api { get; } = new();

    /// <summary>
    /// Web Push: the browsers that subscribed, kept on the app's database, and <c>Push.Send(message)</c> to reach them.
    /// </summary>
    /// <remarks>
    /// Always on while <see cref="Data"/> is. The table and the <c>/_rask/push</c> endpoints work before any VAPID key
    /// pair exists, so a fresh clone starts; without the keys a broadcast reaches nobody and says so in the log, and the
    /// dashboard lists Push as <b>not configured</b> until <c>Rask:Push:VapidKeys</c> is set. A subscription that expired
    /// or that the push service refused is pruned daily (<c>Prune:PushSubscriber</c>).
    /// </remarks>
    public Settings<PushOptions> Push { get; } = new();

    /// <summary>Scheduled point-in-time snapshots of the SQLite file.</summary>
    /// <remarks>
    /// Always on with a SQLite database. On PostgreSQL or SQL Server there is no file to copy: nothing is taken, whatever
    /// <c>Rask:Snapshots</c> says, and the dashboard lists Snapshots as <b>not configured</b> — back such a database up with
    /// its own tools.
    /// </remarks>
    public Settings<SqliteSnapshotOptions> Snapshots { get; } = new();

    /// <summary>
    /// The durable log store. On SQLite it does not need the database — it keeps a SQLite file of its own, so it
    /// survives the restart that hid the log you wanted. On PostgreSQL or SQL Server, with <see cref="Data"/> on, it
    /// keeps the log in the application database's <c>log_entries</c> table instead (unless the app wired a store itself).
    /// Always on, and configured here or under <c>Rask:Logs</c>: it keeps 30 days and at most 100,000 entries by default.
    /// </summary>
    public Settings<LogsOptions> Logs { get; } = new();

    /// <summary>
    /// The UI kit, applied to the whole document: its stylesheet first in <c>&lt;head&gt;</c> and its theme
    /// scope on <c>&lt;html&gt;</c>, so an <c>App</c> is a title and a router.
    /// </summary>
    /// <remarks>
    /// The charset, the viewport and the app's own compiled <c>css/app.css</c> are written either way. Off
    /// leaves the kit out; an <c>App</c> that overrides <c>Shell</c> writes its own <c>&lt;html&gt;</c> regardless.
    /// </remarks>
    public Battery Ui { get; } = new();

    /// <summary>
    /// Where <c>Toast.Success(…)</c> appears and how long it stays: <c>c.Toasts.At(Ui.ToastPosition.TopEnd).For(8.Seconds)</c>.
    /// Read from <c>Rask:Toasts</c> first; what is set here wins.
    /// </summary>
    public ToastOptions Toasts { get; } = new();

    /// <summary>The operator dashboard at <c>/_rask</c>, over every battery's table.</summary>
    public Battery Ops { get; } = new();

    /// <summary>
    /// An installable PWA: the web app manifest, and the service worker that receives Web Push.
    /// </summary>
    /// <remarks>
    /// On by default, because a push subscription is made through the service worker this serves and the
    /// page registers: without it, <c>await Navigator.ServiceWorker.Ready</c> never settles and the Web Push
    /// battery has no browser to keep.
    /// <para>
    /// The default manifest is named after the entry assembly, so an app that configures nothing is
    /// installable. Override any of it, or leave it out entirely with <c>c.Pwa.Off()</c>.
    /// </para>
    /// </remarks>
    public Battery<WebAppManifest> Pwa { get; } = new();

    /// <summary>
    /// The languages this app ships. The <b>first</b> is the default a visitor falls back to when nothing
    /// else matches. Empty — the default — leaves culture support off entirely.
    /// </summary>
    /// <remarks>
    /// A visitor's language is negotiated per request (<c>?culture=</c> beats a remembered cookie, which
    /// beats <c>Accept-Language</c>) and then belongs to their session, so it survives every render over
    /// the live socket. Text comes from <c>Resources/Strings.{culture}.json</c>, compiled into typed
    /// members — a missing key is a build error rather than a blank on the page.
    /// </remarks>
    public IList<string> Cultures { get; } = [];

    /// <summary>
    /// The zone of the clock on the app's wall, as an IANA id: <c>c.TimeZone = "Europe/Budapest"</c>. Unset — the
    /// default — the wall clock is the machine's.
    /// </summary>
    /// <remarks>
    /// <see cref="Clock.Today" /> and a moment's <c>Day</c> read it, and <c>Format.Day</c>/<c>Format.Moment</c> show a
    /// UTC moment on it — the same as <c>AddRask(timeZone: …)</c> on a host wired by hand.
    /// </remarks>
    public string? TimeZone { get; set; }

    /// <summary>The live-runtime options — diff mode, session cap, path base: <c>c.Live.Configure(o =&gt; …)</c>.</summary>
    public Configurable<RaskLiveOptions> Live { get; } = new();

    /// <summary>The server-host limits — frame sizes, rates, grace periods, session resume: <c>c.Server.Configure(o =&gt; …)</c>.</summary>
    public Configurable<RaskServerOptions> Server { get; } = new();

    /// <summary>
    /// Whether a reverse proxy sits in front, so <c>X-Forwarded-For</c>/<c>X-Forwarded-Proto</c> should be
    /// trusted. Off by default.
    /// </summary>
    /// <remarks>
    /// <b>The one host default that stays opt-in.</b> Without it <c>Request.Scheme</c> is <c>http</c>
    /// behind a TLS-terminating proxy, so HSTS never emits and <c>RemoteIpAddress</c> is the proxy rather
    /// than the visitor. But trusting those headers from an arbitrary client lets it forge its own IP, and
    /// whether a proxy is really in front is a fact about the deployment that no code can check — so it is
    /// also read from <c>Rask:BehindProxy</c>, which <c>rask deploy</c> sets when it puts Caddy in front. An
    /// app exposed directly must leave it off.
    /// </remarks>
    public bool BehindProxy { get; set; }

    /// <summary>The liveness/readiness endpoint. <c>rask deploy</c> probes it to gate the blue-green swap.</summary>
    public string HealthPath { get; set; } = "/health";

    /// <summary>Where <c>UseExceptionHandler</c> sends an unhandled exception outside Development.</summary>
    public string ErrorPath { get; set; } = "/error";

    /// <summary>
    /// The connection string for the application database, and for anything derived from it — the
    /// Litestream replica's source path and the snapshot source among them.
    /// </summary>
    /// <remarks>
    /// Read from <c>Rask:ConnectionStrings:App</c> when unset, falling back to a local <c>app.db</c> on SQLite. On
    /// PostgreSQL or SQL Server there is no fallback: a missing connection string fails naming the key to set.
    /// When set, it wins over that key wherever it came from (appsettings, environment, user-secrets).
    /// <c>rask deploy</c> sets that key to a path on the mounted volume, so the database outlives the
    /// container the same way the key ring does.
    /// </remarks>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Work that must happen after the container is built but <b>before anything opens the database</b>.
    /// </summary>
    /// <remarks>
    /// The ordering is the point: a restore that runs after the first query has already lost, and the
    /// failure is a fresh empty database on a machine that was supposed to have recovered. Continuous
    /// backup fills this in for you when a replica URL is configured.
    /// </remarks>
    public Func<IServiceProvider, Task>? RunBeforeDatabaseOpens { get; set; }

    /// <summary>
    /// Whether the app applies its pending migrations when it starts, before any battery's worker runs and before
    /// <see cref="HealthPath"/> answers. On by default.
    /// </summary>
    /// <remarks>
    /// So a new clone or a fresh deploy works with <c>dotnet run</c> alone. Turn it off when something else applies
    /// migrations — a release pipeline running <c>rask db update</c>. Also read from <c>Rask:Database:MigrateOnStart</c>
    /// (<c>Rask__Database__MigrateOnStart</c> in the environment); a value set here wins over the setting.
    /// <para>
    /// <c>c.Data.OwnsSchema(…)</c> says how the migrations apply — taking over an existing schema, a longer timeout — and
    /// this says whether they apply at all: off, nothing applies at start and nothing is taken over.
    /// </para>
    /// </remarks>
    public bool MigrateOnStart
    {
        get => MigrateOnStartSet ?? true;
        set => MigrateOnStartSet = value;
    }

    /// <summary>What code said about <see cref="MigrateOnStart"/>, or null to leave it to configuration.</summary>
    internal bool? MigrateOnStartSet { get; private set; }

    /// <summary>The assembly that called <see cref="RaskApp.Create"/>: the app, and where its migrations live.</summary>
    internal System.Reflection.Assembly? AppAssembly { get; set; }
}
