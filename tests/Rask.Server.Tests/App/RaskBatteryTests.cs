using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Rask.Auth;
using Rask.Background;
using Rask.Caching;
using Rask.Dashboard;
using Rask.Data;
using Rask.Mailing;
using Rask.Outbox;
using Rask.Storage;
using Rask.WebPush;

namespace Rask.Server.Tests.App;

/// <summary>
///     The user type this app declares. Rask ships none — a generator finds the one
///     <see cref="Authenticatable" /> in the project and wires the accounts to it — so a test app that asserts
///     "auth is on by default" has to be an app that has one, the same way a scaffolded app does.
/// </summary>
public sealed class TestUser : Authenticatable;

/// <summary>Collects log messages so a test can assert on what the host said at startup.</summary>
internal sealed class CapturingLoggerProvider : Microsoft.Extensions.Logging.ILoggerProvider
{
    private readonly List<string> _messages = [];

    public IReadOnlyList<string> Messages
    {
        get
        {
            lock (_messages)
            {
                return _messages.ToArray();
            }
        }
    }

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Sink(_messages);

    public void Dispose()
    {
    }

    private sealed class Sink(List<string> messages) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var line = formatter(state, exception);
            lock (messages)
            {
                messages.Add(line);
            }
        }
    }
}

/// <summary>
///     Every battery the <c>Rask</c> package brings is on; <c>Program.cs</c> is where one is turned off.
/// </summary>
/// <remarks>
///     Asserted on the hosted services the app ends up with, rather than on any intermediate on/off record.
///     Each database-backed battery contributes one distinctly named background worker, so the set of them
///     is a direct reading of what was actually wired — and it fails the same way a user would notice, with
///     a processor that is or is not running.
/// </remarks>
[Collection(RaskAppCollection.Name)]
public sealed class RaskBatteryTests
{
    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options);

    /// <summary>A context that maps every battery it is asked to carry, the way a real app's does.</summary>
    private sealed class MappedDbContext(DbContextOptions<MappedDbContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.AddRaskAuth();
            modelBuilder.AddRaskMail();
            modelBuilder.AddRaskCache();
            modelBuilder.AddRaskStorage();
            modelBuilder.AddRaskJobs();
            modelBuilder.AddRaskOutbox();
            modelBuilder.AddRaskWebPush();
        }
    }

    // The workers each battery adds. Names rather than types because the types are internal to their
    // packages, and the name is what an operator sees in a log line anyway.
    private const string Jobs = "JobProcessor`1";
    private const string Mail = "MailProcessor`1";
    private const string Cache = "CacheModelCheck`1"; // its expired rows are a prune (Prune:CacheEntry), not a worker of its own
    private const string Files = "OrphanSweeper`1";
    private const string Outbox = "OutboxProcessor`1";

    // Auth's is not a processor: it is the startup step that decides whether this app still needs a
    // first-run token. It is the only hosted service the battery adds, so it reads the same way.
    private const string Auth = "FirstRunTokenInitializer";

    private static HashSet<string> Workers(Action<RaskApp>? arrange = null, bool withDatabase = true)
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        arrange?.Invoke(app);

        if (withDatabase)
        {
            // The app names its own context, exactly as a real Program.cs does. Nothing else tells Rask
            // which database the pillars belong to — it reads this registration back.
            app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        }

        var built = app.Build<MinimalApp>();
        return built.Services.GetServices<IHostedService>()
            .Select(s => s.GetType().Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static Microsoft.AspNetCore.Builder.WebApplication Built()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        return app.Build<MinimalApp>();
    }

    [Fact]
    public void An_app_that_says_nothing_gets_every_battery()
    {
        // The headline: a Program.cs with no Configure block is an app with all of them running. The
        // absence of code is the meaning.
        var workers = Workers();

        Assert.Contains(Jobs, workers);
        Assert.Contains(Mail, workers);
        Assert.Contains(Cache, workers);
        Assert.Contains(Files, workers);
        Assert.Contains(Outbox, workers);
        Assert.Contains(Auth, workers);
    }

    [Fact]
    public void An_app_that_says_nothing_can_sign_somebody_in()
    {
        // The claim behind "auth is on by default": a Program.cs with no auth code has the three flows.
        // Asserted on the surface an app actually calls, not on the battery's own on/off record.
        using var scope = Built().Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetService<Core.Authentication.IAuth>());
        Assert.NotNull(scope.ServiceProvider.GetService<Core.Authentication.IUserProvider>());
    }

    [Fact]
    public void An_app_with_no_account_type_has_auth_registered_but_quiet()
    {
        // Always registered, never a switch: an app that declares no User : Authenticatable gets no account services,
        // no tables and no endpoints — and nothing said at start, because that is an app without accounts, not a mistake.
        //
        // AuthUser is process-wide and this assembly declares TestUser, so the "no account type" state
        // has to be arranged rather than found — which is also the only way to test it without a second
        // test assembly that deliberately has no user.
        var declared = AuthUser.Type;
        AuthUser.Reset();

        try
        {
            var logs = new CapturingLoggerProvider();
            var app = RaskApp.Create([], b =>
            {
                b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
                b.Logging.Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs);
            });

            var built = app.Build<MinimalApp>();
            using var scope = built.Services.CreateScope();
            using var db = built.Services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>().CreateDbContext();

            Assert.Null(scope.ServiceProvider.GetService<Core.Authentication.IAuth>());
            Assert.Null(built.Services.GetService<AuthOptions>());
            Assert.Null(db.Model.FindEntityType(typeof(Session)));
            Assert.DoesNotContain(built.Services.GetServices<IHostedService>(), s => s.GetType().Name == Auth);
            Assert.DoesNotContain(logs.Messages, m => m.Contains("user type", StringComparison.Ordinal));
        }
        finally
        {
            if (declared is not null)
            {
                // Put it back for whatever runs next in this process.
                typeof(AuthUser).GetMethod(nameof(AuthUser.Use), genericParameterCount: 1, Type.EmptyTypes)!
                    .MakeGenericMethod(declared)
                    .Invoke(null, null);
            }
        }
    }

    [Theory]
    [InlineData(nameof(RaskAppOptions.Jobs))]
    [InlineData(nameof(RaskAppOptions.Outbox))]
    [InlineData(nameof(RaskAppOptions.Mail))]
    [InlineData(nameof(RaskAppOptions.Cache))]
    [InlineData(nameof(RaskAppOptions.Storage))]
    [InlineData(nameof(RaskAppOptions.Push))]
    [InlineData(nameof(RaskAppOptions.Auth))]
    [InlineData(nameof(RaskAppOptions.Logs))]
    [InlineData(nameof(RaskAppOptions.Snapshots))]
    [InlineData(nameof(RaskAppOptions.Api))]
    [InlineData(nameof(RaskAppOptions.Pwa))]
    public void An_always_on_battery_has_settings_but_no_switch(string battery)
    {
        var type = typeof(RaskAppOptions).GetProperty(battery)!.PropertyType;

        var methods = type.GetMethods().Select(m => m.Name).ToList();

        Assert.DoesNotContain("Off", methods);
        Assert.DoesNotContain("On", methods);
        Assert.Contains("Configure", methods);
    }

    private static string? Missing(Microsoft.AspNetCore.Builder.WebApplication built, string battery) =>
        Assert.Single(built.Services.GetServices<Rask.Dashboard.Panels.BatteryStatus>(), s => s.Battery == battery).Missing;

    [Theory]
    [InlineData("Cqrs")]
    [InlineData("Ops")]
    [InlineData("Validation")]
    [InlineData("Ui")]
    public void A_battery_with_nothing_to_configure_is_no_option_at_all(string battery)
    {
        var property = typeof(RaskAppOptions).GetProperty(battery);

        var exists = property is not null;

        Assert.False(exists);
    }

    [Fact]
    public void Mail_without_an_SMTP_server_still_queues_and_the_dashboard_says_it_is_not_configured()
    {
        var built = Built();

        var missing = Missing(built, "Mail");

        Assert.Contains(Mail, built.Services.GetServices<IHostedService>().Select(s => s.GetType().Name));
        Assert.NotNull(built.Services.GetService<IMail>());
        Assert.Contains("Rask:Mail:Smtp:Host", missing, StringComparison.Ordinal);
        Assert.Contains("mail-pickup", missing, StringComparison.Ordinal);
    }

    [Fact]
    public void Mail_with_an_SMTP_server_is_configured()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Mail.Configure(o => o.Smtp = new SmtpOptions { Host = "smtp.example.test" }));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.Null(Missing(built, "Mail"));
    }

    [Fact]
    public void Turning_the_database_off_takes_its_dependents_with_it()
    {
        // They all register as AddRaskX<TContext> and resolve IDbContextFactory<TContext>. Leaving them on
        // without a database would wire pillars onto a context that is not there.
        var workers = Workers(a => a.Configure(c => c.Data.Off()));

        Assert.DoesNotContain(Jobs, workers);
        Assert.DoesNotContain(Mail, workers);
        Assert.DoesNotContain(Cache, workers);
        Assert.DoesNotContain(Files, workers);
        Assert.DoesNotContain(Outbox, workers);

        // Accounts live on the application database like the rest of them.
        Assert.DoesNotContain(Auth, workers);
    }

    [Fact]
    public void An_app_with_no_DbContext_of_its_own_gets_Rask_s_and_the_database_batteries_with_it()
    {
        // The contract this replaces was "no context, no pillars". It changed deliberately: an app now
        // declares entities and nothing else, and RaskAppDbContext maps them — so there is always a
        // database to hang the pillars on, and no app is silently missing its jobs and outbox because it
        // never wrote a context class. Turning the database off is still how an app has none, which
        // Turning_the_database_off_takes_its_dependents_with_it pins.
        var workers = Workers(withDatabase: false);

        Assert.Contains(Jobs, workers);
        Assert.Contains(Outbox, workers);
    }

    [Fact]
    public void The_app_s_own_DbContext_still_wins_over_Rask_s()
    {
        // Registering a context is the whole of opting out: the default is never constructed, and the
        // pillars bind to the app's type. Otherwise an app that outgrew the default would quietly end up
        // with two databases and its jobs running against the empty one.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.NotNull(built.Services.GetService<IDbContextFactory<TestDbContext>>());
        Assert.Null(built.Services.GetService<IDbContextFactory<RaskAppDbContext>>());
    }

    [Fact]
    public void Rask_s_own_context_is_injectable_into_a_scope_as_well_as_through_its_factory()
    {
        // The data guide sends domain operations to plain EF Core: a live page takes the factory, because it
        // outlives any scope, while a CQRS handler or an endpoint takes the context itself. Both have to come
        // out of the one AddDbContextFactory registration the Data battery makes.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));

        var built = app.Build<MinimalApp>();

        Assert.NotNull(built.Services.GetService<IDbContextFactory<RaskAppDbContext>>());

        using var scope = built.Services.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetService<RaskAppDbContext>());
    }

    [Fact]
    public void Migrations_for_Rask_s_context_live_in_the_app_that_called_Create()
    {
        // RaskAppDbContext is declared in this package, so EF would look for its migrations here and find
        // none — on every `rask db update`, and at every start. The app is whoever called Create.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));

        var built = app.Build<MinimalApp>();
        using var context = built.Services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>().CreateDbContext();

        Assert.Equal(typeof(RaskBatteryTests).Assembly, context.GetService<IMigrationsAssembly>().Assembly);
    }

    [Fact]
    public void The_read_context_is_one_EF_s_tooling_never_sees()
    {
        // `dotnet ef` lists every DbContextOptions<T> in the container and refuses to guess between two. The
        // read context has no migrations to add — it reads the tables the write side owns — so it must not
        // be one of them, or `rask db add` needs a --context on every app.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));

        var built = app.Build<MinimalApp>();

        Assert.DoesNotContain(
            built.Services.GetServices<DbContextOptions>(),
            options => options.ContextType == typeof(RaskReadDbContext));
        using var read = built.Services.GetRequiredService<IDbContextFactory<RaskReadDbContext>>().CreateDbContext();
        Assert.NotNull(read.Database.ProviderName);
    }

    [Fact]
    public void The_operator_console_is_gated_on_the_administrator_with_nothing_written()
    {
        // The dashboard shows job payloads, stored email bodies and log lines; merely signed-in would open
        // that to anyone who registered. The scaffold used to write this policy by hand.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));

        var built = app.Build<MinimalApp>();
        var policy = built.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value
            .GetPolicy(RaskDashboardPolicies.Access);

        var roles = Assert.Single(policy!.Requirements.OfType<RolesAuthorizationRequirement>());
        Assert.Contains(RaskRoles.Admin, roles.AllowedRoles);
    }

    [Fact]
    public void An_app_that_names_the_console_s_policy_itself_is_left_alone()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddAuthorization(o =>
            o.AddPolicy(RaskDashboardPolicies.Access, p => p.RequireAuthenticatedUser()));

        var built = app.Build<MinimalApp>();
        var policy = built.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value
            .GetPolicy(RaskDashboardPolicies.Access);

        Assert.Empty(policy!.Requirements.OfType<RolesAuthorizationRequirement>());
    }

    [Fact]
    public void A_battery_is_configured_where_it_is_turned_off()
    {
        // The other half of the block: Off() and setup live together, so there is one place to read how
        // this app differs. The recorded delegate is replayed onto the battery's own options instance.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Mail.Configure(o => o.From = "no-reply@example.test"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.Equal(
            "no-reply@example.test",
            built.Services.GetRequiredService<MailOptions>().From);
    }

    [Fact]
    public void An_app_that_wires_a_battery_itself_wins()
    {
        // Why nothing has to be turned off in order to configure it. The automatic wiring runs last and
        // every AddRaskX is idempotent, keeping the first registration's options — so a direct call in
        // Program.cs is the one that takes effect, and the later one adds nothing.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        app.Services.AddRaskMail<TestDbContext>(o => o.From = "chosen-by-hand@example.test");

        var built = app.Build<MinimalApp>();

        Assert.Equal(
            "chosen-by-hand@example.test",
            built.Services.GetRequiredService<MailOptions>().From);

        // And exactly one worker, not two: AddHostedService uses TryAddEnumerable.
        Assert.Single(built.Services.GetServices<IHostedService>(), s => s.GetType().Name == Mail);
    }

    [Fact]
    public void Storage_on_a_bucket_without_its_keys_starts_on_the_database_and_the_dashboard_says_it_is_not_configured()
    {
        var app = RaskApp.Create([], b =>
        {
            b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            b.Configuration["Rask:Storage:Provider"] = "S3";
            b.Configuration["Rask:Storage:S3:Bucket"] = "uploads";
        });
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.NotNull(built.Services.GetService<IFiles>());
        Assert.Equal(StorageProvider.Database, built.Services.GetRequiredService<StorageOptions>().Provider);
        Assert.Contains("Rask:Storage:S3:AccessKeyId", Missing(built, "Storage"), StringComparison.Ordinal);
    }

    [Fact]
    public void Push_without_a_VAPID_pair_keeps_its_subscriptions_and_the_dashboard_says_it_is_not_configured()
    {
        var built = Built();

        var missing = Missing(built, "Push");

        Assert.NotNull(built.Services.GetService<IPush>());
        Assert.Contains("Rask:Push:VapidKeys", missing, StringComparison.Ordinal);
    }

    [Fact]
    public void Push_with_a_VAPID_pair_is_configured()
    {
        var keys = VapidKeys.Generate();
        var app = RaskApp.Create([], b =>
        {
            b.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            b.Configuration["Rask:Push:VapidKeys:PublicKey"] = keys.PublicKey;
            b.Configuration["Rask:Push:VapidKeys:PrivateKey"] = keys.PrivateKey;
            b.Configuration["Rask:Push:Subject"] = "mailto:ops@example.test";
        });
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.Null(Missing(built, "Push"));
    }

    [Fact]
    public void Storage_on_disk_is_configured()
    {
        var built = Built();

        var missing = Missing(built, "Storage");

        Assert.Null(missing);
    }

    [Fact]
    public void Storage_is_configured_in_the_same_block()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Storage.Configure(o => o.MaxFileSize = 1234));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.NotNull(built.Services.GetService<IFiles>());
        Assert.Equal(1234, built.Services.GetRequiredService<StorageOptions>().MaxFileSize);
    }

    [Fact]
    public void The_outbox_has_settings_but_no_switch_and_is_configured_in_the_same_block()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Outbox.Configure(o => o.BatchSize = 7));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();

        Assert.Equal(7, built.Services.GetRequiredService<OutboxOptions>().BatchSize);
        Assert.DoesNotContain(typeof(RaskAppOptions).GetProperty(nameof(RaskAppOptions.Outbox))!.PropertyType.GetMethods(), m => m.Name == "Off");
    }

    /// <summary>
    /// Every battery's model check, found by name because each type is internal to its own package.
    /// </summary>
    /// <remarks>
    /// Plural, and that is the shape of the decision behind it. The batteries share no assembly —
    /// <c>Rask.Cache</c> has no Rask reference at all — so the check is source-linked into each of them
    /// rather than accumulated in one place, and each reports only itself. The cost is that an app
    /// missing several mappings meets them one restart at a time; the gain is that registering the check
    /// belongs to <c>AddRaskX&lt;TContext&gt;</c>, which is what makes it fire for an app that wires its
    /// batteries directly in <c>Program.cs</c> — the shape every scaffolded app has.
    /// </remarks>
    private static List<IHostedService> ModelChecks(IServiceProvider services) =>
        [.. services.GetServices<IHostedService>()
            .Where(s => s.GetType().Name.EndsWith("ModelCheck`1", StringComparison.Ordinal)
                || s.GetType().Name.EndsWith("ModelCheck`2", StringComparison.Ordinal))];

    [Fact]
    public async Task A_battery_whose_tables_are_not_mapped_fails_at_boot_naming_the_missing_line()
    {
        // The failure this replaces: the app compiles, boots, serves pages and signs people in, then dies
        // on the first request that touches the unmapped battery — "Cannot create a DbSet for 'QueuedMail'"
        // — which in practice is the first password reset anybody asks for. A sample shipped in exactly
        // that state and it took a browser journey to find it.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));

        var built = app.Build<MinimalApp>();
        var checks = ModelChecks(built.Services);

        // One per enabled DB-backed battery: Outbox, Jobs, Auth, Mail, Cache, Storage, Web Push — and Storage's second, for
        // the bytes table its Database provider keeps. Asserted as a count rather
        // than "at least one" because a check that silently stopped being registered is precisely the
        // failure this whole exercise is about — the original guard lived in the meta package and fired
        // for nothing a real app does.
        Assert.Equal(8, checks.Count);

        // The outbox is always on, so it needs its table only once a durable handler exists — this app has none.
        var outbox = Assert.Single(checks, c => c.GetType().Name.StartsWith("OutboxModelCheck", StringComparison.Ordinal));
        await outbox.StartAsync(CancellationToken.None);

        // Storage keeps its bytes in the database by default, so the bytes table is needed too, and says why.
        var bytes = Assert.Single(checks, c => c.GetType().Name.StartsWith("StorageBytesModelCheck", StringComparison.Ordinal));
        Assert.Contains("Database (the default)",
            (await Assert.ThrowsAsync<InvalidOperationException>(() => bytes.StartAsync(CancellationToken.None))).Message,
            StringComparison.Ordinal);

        var messages = new List<string>();
        foreach (var check in checks.Where(c => c != outbox))
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => check.StartAsync(CancellationToken.None));
            messages.Add(error.Message);
        }

        // Each names the LINE to type, not merely that something is wrong. The point of failing here
        // rather than in a request is that the person reading it is the person who can fix it.
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskMail()", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskAuth()", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskJobs()", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskCache()", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskStorage()", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("modelBuilder.AddRaskWebPush()", StringComparison.Ordinal));
        Assert.All(messages, m => Assert.Contains("OnModelCreating", m, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_mapped_app_whose_database_does_not_exist_yet_still_starts()
    {
        // The constraint that decides whether this may fail the boot at all. A freshly scaffolded app
        // boots before its first migration has run, so refusing to start over a missing TABLE would make
        // "every battery is on by default" mean "a new app does not start" — which is exactly why the
        // battery workers tolerate a missing table, and why the failure used to surface in a request.
        //
        // Reading the MODEL rather than the database separates the two: "not mapped" is a code mistake and
        // always wrong; "not migrated yet" is normal and none of this check's business. This context maps
        // everything and points at a file that does not exist, and every check still starts.
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<MappedDbContext>(
            o => o.UseSqlite($"Data Source={Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))}.db"));

        var built = app.Build<MinimalApp>();
        var checks = ModelChecks(built.Services);

        Assert.Equal(8, checks.Count);

        foreach (var check in checks)
        {
            await check.StartAsync(CancellationToken.None);
        }
    }
}
