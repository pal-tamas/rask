using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Rask.Batteries;
using Rask.Core.Authentication;
using Rask.Data;
using Rask.Hosting.Shared;

namespace Rask.Auth;

/// <summary>
///     Signing in at another service: a company's Keycloak or Entra, Auth0, Cognito, Google. The service asks who it is; the session
///     afterwards is the app's own cookie.
/// </summary>
/// <remarks>
///     <para>
///         Add the service's scheme and sign in through the cookie Rask has. The package is ASP.NET's own,
///         <c>Microsoft.AspNetCore.Authentication.OpenIdConnect</c>.
///     </para>
///     <list type="table">
///         <listheader><term>Service</term><description>Its name claim, its role claim</description></listheader>
///         <item><term>Keycloak</term><description><c>preferred_username</c>, <c>roles</c> with the scope <c>roles</c></description></item>
///         <item><term>Auth0</term><description><c>name</c>, a claim an Action of yours adds</description></item>
///         <item><term>AWS Cognito</term><description><c>cognito:username</c>, <c>cognito:groups</c></description></item>
///         <item><term>Duende IdentityServer</term><description><c>name</c>, <c>role</c> with a scope that carries it</description></item>
///     </list>
///     <para>
///         Say that this address is your sign-in page, <c>"Rask": { "Server": { "SignInPath": "/login" } }</c>, so that an open page goes there too.
///         Nothing else changes: <c>[Authorize]</c> sends a visitor to <c>/login</c>, which sends them on, and the roles are the ones the
///         service says. Keep the secret in the environment. How an open page learns that somebody's rights changed there is on
///         <see href="https://rask.sh/docs/guides/live-user/">who a live page belongs to</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A second <c>AddCookie()</c>. The cookie is there and Rask sets it up, so yours changes nothing; what
///         <see href="https://rask.sh/docs/guides/authentication/#settings">Rask:Auth</see> does not say goes into
///         <c>services.Configure&lt;CookieAuthenticationOptions&gt;(…)</c>.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs">
/// // Program.cs
/// builder.Services.AddAuthentication().AddOpenIdConnect(o =>
/// {
///     o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
///     o.Authority = "https://login.example.com/realms/shop";
///     o.ClientId = "shop";
///     o.ClientSecret = builder.Configuration["Login:ClientSecret"];
///     o.ResponseType = "code";
///     o.TokenValidationParameters.NameClaimType = "preferred_username";
///     o.TokenValidationParameters.RoleClaimType = "roles";
/// });
///
/// app.MapGet("/login", (string? returnUrl) => Results.Challenge(
///     new() { RedirectUri = returnUrl ?? "/" }, [OpenIdConnectDefaults.AuthenticationScheme]));
/// app.MapPost("/logout", () => Results.SignOut(
///     new() { RedirectUri = "/" }, [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
///     </code>
/// </example>
/// <page address="authentication-providers" description="Sign in with Keycloak, Entra, Auth0, Cognito or any OpenID Connect service in a C# web app, and keep the session in a cookie of the app itself." title="Signing in elsewhere" group="Auth" order="4" steps="none" search="OpenID Connect sign-in for a C# web app" />
public static class RaskAuthServiceCollectionExtensions
{
    /// <summary>
    /// Adds accounts over the application's own context and user type: sessions, the cookie scheme, and the
    /// host-neutral <c>IAuth</c> the pages and endpoints are written against.
    /// </summary>
    /// <typeparam name="TContext">The application context that owns the account tables.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the options, after the <c>Rask:Auth</c> configuration section.</param>
    /// <remarks>
    /// Map the tables with <c>modelBuilder.AddRaskAuth()</c> in <c>OnModelCreating</c>, then create the
    /// schema with <c>rask db add AddAuth &amp;&amp; rask db update</c>.
    /// </remarks>
    public static IServiceCollection AddRaskAuth<TContext>(
        this IServiceCollection services, Action<AuthOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        // The app's account type, found at compile time by the generator. An app that declares none
        // gets no auth — which is the honest outcome, and the alternative (inventing a user type) is
        // what this change removed.
        return AuthUser.Binding?.Add<TContext>(services, configure) ?? services;
    }

    /// <summary>
    /// Adds accounts for a named user type, when an app would rather say which than let the generator
    /// find it.
    /// </summary>
    /// <typeparam name="TContext">The application context that owns the account tables.</typeparam>
    /// <typeparam name="TUser">The application's user entity.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the options, after the <c>Rask:Auth</c> configuration section.</param>
    /// <remarks>
    /// <see cref="AuthOptions"/> reads the <c>Rask:Auth</c> configuration section first and then
    /// <paramref name="configure"/>, so code wins — and a deployed app takes its first-run
    /// token from the environment (<c>Rask__Auth__FirstRunToken</c>) without it appearing in source.
    /// A value that is out of range stops the host starting. A second call registers nothing: the first call's options win,
    /// so configure it once.
    /// </remarks>
    public static IServiceCollection AddRaskAuth<TContext, TUser>(
        this IServiceCollection services, Action<AuthOptions>? configure = null)
        where TContext : DbContext
        where TUser : Aggregate<Guid>, IAccount, new() =>
        services.AddRaskAuth<TContext, TUser, Guid>(configure);

    /// <summary>
    /// Adds accounts for a named user type and key, when an app would rather say which than let the generator find
    /// them: <c>services.AddRaskAuth&lt;AppDb, User, string&gt;()</c>.
    /// </summary>
    /// <typeparam name="TContext">The application context that owns the account tables.</typeparam>
    /// <typeparam name="TUser">The application's user entity.</typeparam>
    /// <typeparam name="TKey">Its key: a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />, a typed id over one of them, or a <see cref="string" /> holding a <see cref="Guid" />.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the options, after the <c>Rask:Auth</c> configuration section.</param>
    /// <returns>The same service collection.</returns>
    /// <remarks>
    /// An account that signs in by name (<see cref="SignInNameAttribute">[SignInName]</see>) has no address, so
    /// <see cref="AuthOptions.RequireConfirmedEmail" /> stops the host starting there.
    /// </remarks>
    /// <exception cref="NotSupportedException"><typeparamref name="TKey" /> is none of them.</exception>
    /// <exception cref="InvalidOperationException">The user type's <see cref="SignInNameAttribute">[SignInName]</see> cannot be one.</exception>
    public static IServiceCollection AddRaskAuth<TContext, TUser, TKey>(
        this IServiceCollection services, Action<AuthOptions>? configure = null)
        where TContext : DbContext
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(services);
        AccountKey<TKey>.Require(typeof(TUser));
        AccountName<TUser, TKey>.Require();

        // A repeat call is a no-op rather than a second registration beside the first.
        if (!services.AddRaskOptions<AuthOptions>(
                "Rask:Auth", static (section, o) => section.Bind(o), configure, Validate<TUser, TKey>))
        {
            return services;
        }

        AddAccounts<TContext, TUser, TKey>(services);
        AddHostedParts<TContext, TUser, TKey>(services);
        AddCookieScheme(services);

        // AddRask() also calls this; it is idempotent, and Rask.Auth must not depend on being wired
        // after the host.
        services.AddAuthorization();

        return services;
    }

    private static void AddAccounts<TContext, TUser, TKey>(IServiceCollection services)
        where TContext : DbContext
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        services.TryAddSingleton(Clock.TimeProvider); // Rask's clock, so Clock.Fake moves this battery's time too
        services.TryAddSingleton<FirstRunToken>();
        services.TryAddSingleton<IInstanceClaimStore, InstanceClaimStore<TContext, TUser>>();
        services.TryAddSingleton<IAuthContexts, AuthContexts<TContext>>();

        // The keys reset and confirmation links are sealed with — the same keys the cookie is.
        services.AddDataProtection();

        // The client address a throttle is keyed on, for a sign-in that arrives through a component rather than a request.
        services.AddHttpContextAccessor();

        // Built from the built options: nothing here can read the Rask:Auth section any earlier than the container.
        services.TryAddSingleton(static sp =>
        {
            var auth = sp.GetRequiredService<AuthOptions>();
            return new PasswordHasher(auth.PasswordHashing, auth.BcryptWorkFactor);
        });
        services.TryAddSingleton(static sp => new AuthThrottle(sp.GetRequiredService<TimeProvider>())
        {
            Limit = sp.GetRequiredService<AuthOptions>().SignInAttemptsPerMinute,
        });
        services.TryAddSingleton<AuthTokens>();
        services.TryAddSingleton(static sp => new AccountSlowdown(sp.GetRequiredService<TimeProvider>()));

        // Passkey ceremonies: the sealed challenges, and what a ceremony is verified against.
        services.TryAddSingleton<PasskeyChallenges>();
        services.TryAddSingleton<PasskeySite>();
        services.TryAddSingleton<IAuthSessions, AuthSessions<TContext, TUser, TKey>>();
        // Its reads compiled at start, before the host listens, instead of by the first visit and sign-in (AuthWarmUp).
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWarmUp, AuthWarmUp<TContext, TUser, TKey>>());
        services.TryAddScoped<AuthCookieEvents>();

        services.TryAddScoped<AuthMail>();

        // Where a reader nobody signed in is sent, wherever the app runs: a first request, an open page, a test's visit.
        services.TryAddSingleton(static sp => new SignInPage(sp.GetRequiredService<AuthOptions>().LoginPath));

        // What a test's Rendered.Visit(url).As(user) signs in with: the principal this battery issues for that user.
        services.TryAddSingleton<IPrincipalFor, AuthUserPrincipals<TContext, TUser, TKey>>();

        // What a job enqueued by a user runs as: their principal now, cut to the rights they had at enqueue.
        services.TryAddSingleton<IAccountPrincipals, AccountPrincipals<TUser, TKey>>();

        services.AddScoped<AccountService<TUser, TKey>>();
        services.TryAddSingleton<PasswordResetQueue>();

        // The endpoints resolve the store without naming the user type — MapRaskAuth() is a
        // parameterless extension method, so it has no way to know which one this app configured.
        services.TryAddScoped<IAccountFlows>(sp => sp.GetRequiredService<AccountService<TUser, TKey>>());

        // An administrator's create, rename, set-password and remove: Accounts.Create(…) and the injectable IAccounts.
        services.TryAddScoped<IAccounts, AccountAdministration<TUser, TKey>>();
    }

    private static void AddHostedParts<TContext, TUser, TKey>(IServiceCollection services)
        where TContext : DbContext
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        // Whatever the Rask host adds on top: an IAuth bound to its sign-in relay, and email bodies
        // rendered from real components. Null on a host that renders none, which is the whole point of
        // this package — see AuthHost.
        //
        // BEFORE the defaults below, because every registration here is TryAdd and TryAdd is
        // FIRST-wins. Registering a default first would make the host's contribution a silent no-op:
        // the app would still start, still sign people in, and quietly send the plain-HTML emails
        // instead of its own.
        AuthHost.EnsureHostLoaded();
        AuthHost.Services?.Register<TUser, TKey>(services);

        // The bodies for the confirmation and reset emails, when the host contributed none.
        services.TryAddSingleton<IAuthEmailBodies, AuthEmailBodies>();

        // Before the first-run token initializer, so an app whose model never mapped the account tables
        // fails the boot with the line to type rather than at the first registration. See BatteryModelCheck: this reads the
        // MODEL, never the database, so an app that has not run `rask db update` yet still starts.
        services.AddHostedService<AuthModelCheck<TContext, TUser>>();

        services.AddHostedService<FirstRunTokenInitializer>();
        services.AddHostedService<PasswordResetSender<TUser, TKey>>();

        // A PasswordHash an app's own aggregate makes outside any work (a seeder) hashes as the sign-in does.
        services.AddHostedService<PasswordHashingAtStart>();

        // Ended and expired sessions are pruned by Session's own b.Prune(…) (Prune:Session), which Rask.Jobs runs.
    }

    private static void AddCookieScheme(IServiceCollection services)
    {
        // The cookie scheme is Rask.Auth's, unconditionally: cookies are the only session Rask
        // authenticates, so the battery owns the scheme rather than standing down when the app has
        // wired authentication of its own. An external provider still composes — it adds a CHALLENGE
        // scheme (AddOpenIdConnect, AddGoogle, …) beside this one and signs in through it, which is the
        // ordinary ASP.NET arrangement and the one https://rask.sh/docs/guides/authentication-providers/ now documents. An
        // app that needs a cookie knob AuthOptions does not carry configures the same named options
        // after AddRaskAuth.
        //
        // AddAuthentication is safe to repeat: it re-registers the core services idempotently and adds
        // one more IConfigureOptions, so calling it here after (or before) the app's own call just
        // leaves the cookie scheme as the default — which is what a Rask app wants either way, since
        // this is the scheme IAuthSignIn drives and the redeem endpoint writes.
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme);

        // Registering the scheme ITSELF is the one step that is not idempotent: AuthenticationOptions
        // .AddScheme throws "Scheme already exists" — lazily, when the options are first materialised,
        // so the app dies on its first request with a message naming no line to delete. An app carrying
        // a hand-written AddAuthentication().AddCookie() from before this battery is exactly that case,
        // so add the entry only when nothing else already did. The settings below are applied either
        // way: owning the scheme means Rask's configuration wins, not that the app fails to start.
        services.Configure<AuthenticationOptions>(o =>
        {
            if (!o.SchemeMap.ContainsKey(CookieAuthenticationDefaults.AuthenticationScheme))
            {
                o.AddScheme<CookieAuthenticationHandler>(
                    CookieAuthenticationDefaults.AuthenticationScheme, displayName: null);
            }
        });

        // The rest of what AddCookie() wires. Each of these is idempotent on its own, so they run
        // whether or not the scheme entry above was already there.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IPostConfigureOptions<CookieAuthenticationOptions>, PostConfigureCookieAuthenticationOptions>());
        services.TryAddTransient<CookieAuthenticationHandler>();

        // Named options, configured last, so these beat an app's own AddCookie(...) delegate.
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<AuthOptions, TimeProvider>(static (o, auth, clock) =>
            {
                // Rask's clock, so a cookie's expiry is read on the same time as its session row's.
                o.TimeProvider = clock;
                o.Cookie.Name = auth.CookieName;
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                // Lax, not Strict: Strict withholds the cookie on the first navigation that arrives
                // from another site, so a visitor following a link into a protected page would land
                // signed-out and be bounced to /login despite having a valid session.
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.LoginPath = auth.LoginPath;
                o.LogoutPath = auth.LogoutPath;
                o.AccessDeniedPath = auth.AccessDeniedPath;
                o.ExpireTimeSpan = auth.ExpireTimeSpan;
                o.SlidingExpiration = auth.SlidingExpiration;

                // The session rows: a sign-in starts one, a sign-out ends it, every request resumes it. See AuthCookieEvents.
                o.EventsType = typeof(AuthCookieEvents);
            });
    }

    // The values themselves, refused here — which is to say at host start.
    private static void Validate<TUser, TKey>(AuthOptions options)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        options.Validate();

        // Nobody could ever sign in: the confirmation link it waits for has no address to go to.
        if (options.RequireConfirmedEmail && !AccountName<TUser, TKey>.IsEmail)
        {
            throw new InvalidOperationException(
                $"Rask:Auth:RequireConfirmedEmail is on, but {typeof(TUser).Name} signs in with "
                + $"{AccountName<TUser, TKey>.Property!.Name} and has no address to confirm. Turn it off.");
        }
    }
}
