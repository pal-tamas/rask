namespace Rask.Auth;

/// <summary>
/// How this app's authentication differs from the default.
/// </summary>
/// <remarks>
/// Every value here already has a working default, so an app that configures nothing still registers,
/// signs in and signs out. What is written here is only the exceptions.
/// <example>
/// <code>
/// app.Configure(c => c.Auth.Configure(o =>
/// {
///     o.CookieName = "shop.auth";
///     o.MinimumPasswordLength = 12;
///     o.PasswordHashing = PasswordHashing.Bcrypt;
/// }));
/// </code>
/// </example>
/// </remarks>
public sealed class AuthOptions
{
    private string _apiPrefix = "/api/auth";
    private int _minimumPasswordLength = 8;

    /// <summary>The name of the authentication cookie.</summary>
    public string CookieName { get; set; } = "rask.auth";

    /// <summary>
    /// Where an unauthenticated visitor is sent. Defaults to <c>/login</c>, which is also
    /// <c>RouteAuthorizationGuard.ChallengePath</c> — the path the route guard has always redirected to.
    /// </summary>
    /// <remarks>
    /// <b>This moves the redirect, not the page.</b> The sign-in page <c>rask new</c> writes into
    /// <c>Features/Auth</c> is routed at <c>/login</c>; point this somewhere else and move its <c>[Route]</c> with it.
    /// </remarks>
    public string LoginPath { get; set; } = "/login";

    /// <summary>Where a visitor creates an account.</summary>
    public string RegisterPath { get; set; } = "/register";

    /// <summary>Where a signed-in visitor signs out.</summary>
    public string LogoutPath { get; set; } = "/logout";

    /// <summary>Where an authenticated but unauthorized visitor is sent.</summary>
    public string AccessDeniedPath { get; set; } = "/forbidden";

    /// <summary>Where a confirmation link lands.</summary>
    public string ConfirmEmailPath { get; set; } = "/confirm-email";

    /// <summary>Where a reset link lands.</summary>
    public string ResetPasswordPath { get; set; } = "/reset-password";

    /// <summary>
    /// Whether an account must confirm its email address before it can sign in. <b>Off by default.</b>
    /// </summary>
    /// <remarks>
    /// Turn it on for production, in one line. It is off by default because a freshly scaffolded app has
    /// no SMTP configured — with the gate on, the first registration would succeed and then be unable to
    /// sign in, including yours, and the confirmation email needed to fix it is the one that cannot be
    /// sent. Off, the confirmation is still sent; it simply does not block the door.
    /// <example>
    /// <code>
    /// app.Configure(c => c.Auth.Configure(o => o.RequireConfirmedEmail = true));
    /// </code>
    /// </example>
    /// </remarks>
    public bool RequireConfirmedEmail { get; set; }

    /// <summary>How long a confirmation or reset link stays valid. Defaults to one hour.</summary>
    /// <remarks>
    /// This is what the email tells the reader, and what the token check enforces. Both are set from here so
    /// they cannot drift into a message that promises longer than the token allows.
    /// </remarks>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(1);

    // The least time a reset request takes to answer, so an address with an account is answered no later than one without.
    // Internal: a number to tune in tests, not a setting an app has reason to move.
    internal TimeSpan ResetAnswerFloor { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>The subject line of the confirmation email.</summary>
    public string ConfirmEmailSubject { get; set; } = "Confirm your email address";

    /// <summary>The subject line of the password-reset email.</summary>
    public string ResetPasswordSubject { get; set; } = "Reset your password";

    /// <summary>
    /// The subject line of the email an account's owner gets when somebody registers with their address while
    /// <see cref="RequireConfirmedEmail" /> is on.
    /// </summary>
    public string AlreadyRegisteredSubject { get; set; } = "You already have an account";

    /// <summary>
    /// The absolute origin to build email links against, when the app cannot know it from a request.
    /// </summary>
    /// <remarks>
    /// A link in an email has to be absolute, and the request that triggers it is a WebSocket frame or
    /// a POST rather than the navigation the visitor will make. Left unset, Development uses the origin of
    /// the request that started the flow; everywhere else no link email is sent (and the log says so),
    /// because a request's Host header is chosen by whoever sends it. Read from
    /// <c>Rask:Auth:PublicOrigin</c>; <c>rask deploy --domain</c> sets it.
    /// </remarks>
    public string? PublicOrigin { get; set; }

    /// <summary>
    ///     Issues a bearer token from the login endpoint, beside the cookie, for callers that ask for one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Off by default, and cookie stays the default everywhere. A cookie is the only session that
    ///         never reaches JavaScript, so it is what a browser app should keep using; bearer exists for
    ///         the callers a cookie cannot serve — a native client, a CLI, a service-to-service call.
    ///     </para>
    ///     <para>
    ///         Turning it on REQUIRES <see cref="BearerSigningKey" />. Outside Development an app that
    ///         asks for bearer without a usable key refuses to start, on the same reasoning as
    ///         <c>MailOptions.From</c>: an operator who believes they enabled bearer, and whose app
    ///         quietly did not, is the more expensive failure. In Development it warns and stays on
    ///         cookies so a first run needs no configuration at all.
    ///     </para>
    /// </remarks>
    public bool Bearer { get; set; }

    /// <summary>
    ///     The key bearer tokens are signed with. At least 32 bytes; required when
    ///     <see cref="Bearer" /> is on.
    /// </summary>
    /// <remarks>
    ///     Configuration and nowhere else — a key generated at startup does not survive a restart and is
    ///     not shared between instances, so every token would die on deploy and nothing would work behind
    ///     two replicas. It is read from <c>Rask:Auth:BearerSigningKey</c>. Keep it out of source:
    ///     user-secrets in development, the environment (<c>Rask__Auth__BearerSigningKey</c>) or a secret
    ///     store in production.
    /// </remarks>
    public string? BearerSigningKey { get; set; }

    /// <summary>
    ///     How long an issued bearer token is good for. Short on purpose: there is no refresh token.
    /// </summary>
    /// <remarks>
    ///     A refresh token needs a revocation story, revocation needs storage, and that is a much larger
    ///     feature than this one. A short access token is honest about what it is — when it expires the
    ///     caller signs in again.
    /// </remarks>
    public TimeSpan BearerLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>The <c>iss</c> claim, and what the validator requires.</summary>
    public string BearerIssuer { get; set; } = "rask";

    /// <summary>The <c>aud</c> claim, and what the validator requires.</summary>
    public string BearerAudience { get; set; } = "rask";

    /// <summary>How long a session lasts without being used. Defaults to 14 days.</summary>
    public TimeSpan ExpireTimeSpan { get; set; } = TimeSpan.FromDays(14);

    /// <summary>Whether activity extends the session. On by default.</summary>
    public bool SlidingExpiration { get; set; } = true;

    /// <summary>
    /// The time of day every session ends, on the wall clock of <c>Clock.Zone</c> — <c>new TimeOnly(0, 0)</c> signs
    /// everybody out at midnight. Off (<see langword="null" />) by default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A session then lasts <see cref="ExpireTimeSpan" /> (a bearer token's, <see cref="BearerLifetime" />) or until the
    /// next such moment, whichever comes first, and activity never slides it past that moment. It holds for the cookie,
    /// its session row, and every bearer token Rask.Auth issues, whose <c>exp</c> and <c>expires_in</c> say the same. A
    /// live page past it is signed out at its next event or reconnect, as an expired session always is.
    /// </para>
    /// <para>
    /// On the days the clock changes: a time the clock skips (spring forward) takes effect when the clock jumps past it,
    /// and a time it shows twice (fall back) takes effect the first time. Midnight is neither in Europe.
    /// </para>
    /// <example>
    /// <code>
    /// "Rask": { "Auth": { "ExpireDailyAt": "00:00" } }
    /// </code>
    /// </example>
    /// </remarks>
    public TimeOnly? ExpireDailyAt { get; set; }

    /// <summary>
    /// When a session started or used at <paramref name="now" /> for <paramref name="lifetime" /> ends: then, or at the
    /// next <see cref="ExpireDailyAt" /> after now, whichever is first.
    /// </summary>
    internal DateTimeOffset ExpiresAt(DateTimeOffset now, TimeSpan lifetime)
    {
        var expires = now + lifetime;
        if (ExpireDailyAt is not { } at)
        {
            return expires;
        }

        var daily = DailyExpiry.After(now, at, Clock.Zone);
        return daily < expires ? daily : expires;
    }

    /// <summary>
    /// Whether the first account to register becomes an administrator. On by default.
    /// </summary>
    /// <remarks>
    /// It removes the worst onboarding step in self-hosted software — "the app is deployed, now how do I
    /// create the first admin?" — without a seeding migration or a create-admin command. Every account
    /// after the first is an ordinary user. See <see cref="RequireFirstRunToken"/> for the exposure this
    /// opens and how it is closed.
    /// </remarks>
    public bool FirstUserIsAdmin { get; set; } = true;

    /// <summary>
    /// Whether visitors may create their own account. <see cref="Auth.Registration.Open" /> by default.
    /// </summary>
    /// <remarks>
    /// <see cref="Auth.Registration.Closed" /> is for an app whose accounts an administrator hands out: the register
    /// endpoint is not mapped and <c>IAuth.Register</c> refuses with <c>AuthError.NotAllowed</c>, while
    /// <c>IAccounts.Create</c> keeps working. An instance with no accounts can still be claimed once, with the first-run
    /// token, so a fresh deployment is not left without an administrator.
    /// <example>
    /// <code>
    /// app.Configure(c => c.Auth.Configure(o => o.Registration = Registration.Closed));
    /// </code>
    /// </example>
    /// </remarks>
    public Registration Registration { get; set; } = Registration.Open;

    /// <summary>
    /// The role that may choose a tenant to act in (<c>IAuth.ActInTenant</c>). <see cref="Role.Admin" /> by
    /// default; <see langword="null" /> turns choosing off.
    /// </summary>
    /// <remarks>
    /// Only a user who belongs to no tenant of their own may choose, whatever roles they hold: somebody signed in to
    /// one customer never acts in another. The role is read from the user's row at every request, so taking it away
    /// takes the chosen tenant with it.
    /// </remarks>
    public Role? ActInTenantRole { get; set; } = Role.Admin;

    /// <summary>
    /// Whether the <b>first</b> registration must present the first-run token. On by default.
    /// </summary>
    /// <remarks>
    /// An app deployed with an empty user table and an open registration page is a land-grab: whoever
    /// reaches it first owns the instance. The token closes that window. It is generated on first
    /// startup, written to the log, and dies the moment an account exists — every registration after the
    /// first is an ordinary open one. Turn this off only where reaching the app at all already proves
    /// you are the operator.
    /// </remarks>
    public bool RequireFirstRunToken { get; set; } = true;

    /// <summary>
    /// The first-run token, when you would rather supply it than read the generated one from the log.
    /// </summary>
    /// <remarks>
    /// Set this from configuration — <c>Rask:Auth:FirstRunToken</c>, or <c>Rask__Auth__FirstRunToken</c> in
    /// the environment — to make a deployment's token predictable, so whoever deploys can hand out the
    /// claim URL without reading the log. Left <c>null</c>, a cryptographically random one is generated
    /// at startup while the user table is empty.
    /// </remarks>
    public string? FirstRunToken { get; set; }

    /// <summary>The shortest password accepted. Defaults to 8.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 6.</exception>
    public int MinimumPasswordLength
    {
        get => _minimumPasswordLength;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 6);
            _minimumPasswordLength = value;
        }
    }

    /// <summary>The bcrypt cost <see cref="PasswordHashing.Bcrypt" /> uses when none is configured.</summary>
    public const int DefaultBcryptWorkFactor = 12;

    private int _bcryptWorkFactor = DefaultBcryptWorkFactor;

    /// <summary>Which algorithm new password hashes are made with. PBKDF2 by default.</summary>
    /// <remarks>
    /// Changing it is safe on a live app: every format is still read, and each user's hash moves to this one the next
    /// time they sign in.
    /// <example>
    /// <code>
    /// app.Configure(c => c.Auth.Configure(o => o.PasswordHashing = PasswordHashing.Bcrypt));
    /// </code>
    /// </example>
    /// </remarks>
    public PasswordHashing PasswordHashing { get; set; } = PasswordHashing.Pbkdf2;

    /// <summary>The bcrypt cost, from 4 to 31. Defaults to 12. Each step doubles the work.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 4 or above 31.</exception>
    public int BcryptWorkFactor
    {
        get => _bcryptWorkFactor;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 4);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 31);
            _bcryptWorkFactor = value;
        }
    }

    /// <summary>How many failed sign-ins one address may have from one client per minute. Defaults to 5.</summary>
    /// <remarks>
    /// The limit is on the attempt, never the account: after it, that client waits out the minute and the account's owner,
    /// signing in from anywhere else, is not affected.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    public int SignInAttemptsPerMinute
    {
        get => _signInAttemptsPerMinute;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _signInAttemptsPerMinute = value;
        }
    }

    private int _signInAttemptsPerMinute = 5;

    /// <summary>
    /// The path the <c>register</c>, <c>login</c>, <c>logout</c> and <c>me</c> endpoints sit under.
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty, or does not start with <c>/</c>.</exception>
    public string ApiPrefix
    {
        get => _apiPrefix;
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);

            if (!value.StartsWith('/'))
            {
                throw new ArgumentException(
                    $"The auth API prefix must start with '/', but was '{value}'.", nameof(value));
            }

            _apiPrefix = value.Length > 1 ? value.TrimEnd('/') : value;
        }
    }

    /// <summary>Whether an account may add passkeys and sign in with them. On by default.</summary>
    /// <remarks>
    /// Passwords are unaffected either way: a passkey is another way in, never a replacement. Turning this off hides the
    /// "Sign in with a passkey" button and refuses the passkey endpoints; passkeys already added stay in the table and
    /// work again the moment it is turned back on.
    /// </remarks>
    public bool Passkeys { get; set; } = true;

    /// <summary>
    /// The domain passkeys are bound to. Defaults to the host of <see cref="PublicOrigin" />, else the request's.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A bare registrable domain — <c>example.com</c>, never <c>https://example.com</c> and never a port. A passkey
    /// made for one of these can only ever be used on it, which is what makes passkeys unphishable, and which is also
    /// why <b>changing it invalidates every passkey already registered</b>. Set it to the parent domain
    /// (<c>example.com</c>) if the app is served from several subdomains and one passkey should work on all of them.
    /// </para>
    /// </remarks>
    public string? PasskeyRelyingPartyId { get; set; }

    /// <summary>The site name the platform's passkey dialog shows. Defaults to the entry assembly's name.</summary>
    public string? PasskeyRelyingPartyName { get; set; }

    /// <summary>
    /// The origins a passkey ceremony may come from. Defaults to <see cref="PublicOrigin" />, else the request's.
    /// </summary>
    /// <remarks>
    /// Full origins, scheme and all — <c>https://app.example.com</c>. Add one per subdomain the app is served from.
    /// A ceremony from anywhere else is refused, whatever it signed.
    /// </remarks>
    public IList<string> PasskeyOrigins { get; } = [];

    /// <summary>Throws when the options cannot produce a working app.</summary>
    internal void Validate()
    {
        NotEmpty(CookieName, nameof(CookieName));
        NotEmpty(LoginPath, nameof(LoginPath));
        NotEmpty(RegisterPath, nameof(RegisterPath));
        NotEmpty(LogoutPath, nameof(LogoutPath));
        NotEmpty(ConfirmEmailPath, nameof(ConfirmEmailPath));
        NotEmpty(ResetPasswordPath, nameof(ResetPasswordPath));

        if (ExpireTimeSpan <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"ExpireTimeSpan ({ExpireTimeSpan}): the session lifetime must be positive.");
        }

        if (TokenLifetime <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"TokenLifetime ({TokenLifetime}): the token lifetime must be positive.");
        }

        // Caught at startup rather than at the first ceremony: an RP id with a scheme or a port hashes to something no
        // browser will ever produce, so every passkey would fail to verify with nothing to point at.
        if (PasskeyRelyingPartyId is { } rpId
            && (rpId.Contains("://", StringComparison.Ordinal) || rpId.Contains(':') || rpId.Contains('/')))
        {
            throw new InvalidOperationException(
                $"PasskeyRelyingPartyId: the passkey relying party id must be a bare domain such as 'example.com', but was '{rpId}'.");
        }
    }

    private static void NotEmpty(string? value, string setting)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{setting} must not be empty.");
        }
    }
}
