using System.Globalization;
using System.Security.Claims;

namespace Rask.Data;

/// <summary>
///     Who the work in flight is for: the signed-in user and their principal — read from anywhere, with nothing
///     injected.
/// </summary>
/// <remarks>
///     <para>
///         A Rask read or write is a static call that opens its own context — <c>Product.Where(…)</c>,
///         a <c>Product.Create(…)</c> factory — so there is no constructor to inject a user into. These values
///         are ambient instead, and flow on <see cref="AsyncLocal{T}" /> so they follow an <c>await</c>:
///         <code>
/// public static Product Create(string name) => new()
/// {
///     Name = name,
///     OwnerId = User.Current!.Id,
/// };
///         </code>
///     </para>
///     <para>
///         <b>Where they are set.</b> A Rask app sets them for a live session's work, for every HTTP request
///         (an API endpoint, a CQRS endpoint) and for a background job, which runs as the user and tenant its
///         row recorded when it was enqueued. Outside all of those — a hosted service's own loop, startup — the
///         answers are <see langword="null" />, and <c>User.Current!</c> throws rather than let an anonymous write
///         through looking like a signed-in one.
///     </para>
///     <para>
///         The user's and the tenant's own rows are <c>User.Current</c> and <c>Tenant.Current</c>, once the app's
///         aggregates say <see cref="IUser" /> and <see cref="ITenant" />: the build generates them, typed as the
///         aggregate's read face, and they come from a cache the framework fills as the work starts.
///     </para>
/// </remarks>
// Rask.Wire declares Current — every app has it, and it carries Current.Cancellation. The data layer adds who the
// work is for, as static extensions, so the call site stays Current.Principal wherever Rask.Data is referenced.
public static class CurrentUser
{
    private static readonly AsyncLocal<UserScope?> AmbientUser = new();
    private static readonly AsyncLocal<ClaimsPrincipal?> AmbientPrincipal = new();

    // What RunFor puts in the principal slot for work run as nobody: a principal is never read from it (Db.PrincipalIn).
    private static readonly ClaimsPrincipal NoPrincipal = new(new ClaimsIdentity());

    extension(Current)
    {
        /// <summary>
        ///     The signed-in principal of the session or request in flight, or <see langword="null" /> when the
        ///     work is not running for one.
        /// </summary>
        /// <remarks>
        ///     <para>
        ///         Anonymous work in a session or request still has a principal — an unauthenticated one — so
        ///         <c>Current.Principal?.Identity?.IsAuthenticated</c> is the sign-in check, and
        ///         <c>User.Current</c> is null for it.
        ///     </para>
        ///     <para>
        ///         <c>Current.UseUser</c> does not change this. A job run for a user has that user's id and no
        ///         principal: nobody signed in to run it, and a principal rebuilt from the id would claim roles
        ///         the job never checked.
        ///     </para>
        /// </remarks>
        public static ClaimsPrincipal? Principal => Db.PrincipalFromScope();

        /// <summary>
        ///     The value of the first <paramref name="type" /> claim <c>Current.Principal</c> carries, or
        ///     <see langword="null" /> when it carries none or nobody is signed in.
        /// </summary>
        /// <param name="type">The claim type, such as <c>"department"</c> or <see cref="ClaimTypes.Email" />.</param>
        /// <returns>The claim's value, or <see langword="null" />.</returns>
        /// <remarks>
        ///     Read from the principal of the work in flight, so it answers the same on the first GET, inside a live
        ///     event — after the session revalidated the user — and in an HTTP request:
        ///     <code>
        ///     var department = Current.Claim("department");
        ///     </code>
        ///     A background job has no principal (see <c>Current.Principal</c>), so it answers
        ///     <see langword="null" /> there.
        /// </remarks>
        public static string? Claim(string type)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(type);
            return Current.Principal?.FindFirst(type)?.Value;
        }

        /// <summary>
        ///     Whether the signed-in user holds <paramref name="role" />; <see langword="false" /> when nobody is
        ///     signed in.
        /// </summary>
        /// <param name="role">The role; the principal's role claims carry its name.</param>
        /// <returns><see langword="true" /> when the signed-in principal is in the role.</returns>
        /// <remarks>
        ///     <c>ClaimsPrincipal.IsInRole</c> on <c>Current.Principal</c>, answered only for an authenticated one:
        ///     an anonymous principal is never in a role, whatever claims it carries. Like <c>Current.Claim</c>, it
        ///     answers the same on the first GET and inside a live event, and <see langword="false" /> in a
        ///     background job, which has no principal.
        ///     <code>
        ///     if (Current.IsInRole(Role.Admin)) { … }
        ///     </code>
        /// </remarks>
        public static bool IsInRole(Role role)
        {
            if (string.IsNullOrWhiteSpace(role.Name))
            {
                throw new ArgumentException("A role has a name: Role.Admin, new Role(\"billing\").", nameof(role));
            }

            return Current.Principal is { Identity.IsAuthenticated: true } principal && principal.IsInRole(role.Name);
        }

        /// <summary>
        ///     Whether the signed-in user may choose a tenant to act in — what decides whether a page shows its
        ///     tenant picker; <see langword="false" /> when nobody is signed in.
        /// </summary>
        /// <remarks>
        ///     The rules the app's <c>MapRaskTenantChoice</c> keeps, read from <c>Current.Principal</c>: the user holds
        ///     its <c>Role</c> (admin) and does not <c>BelongsToTenant</c>. The same answer its endpoint gives, so a
        ///     picker shown is one whose choice is allowed. <see langword="false" /> in an app that maps no tenant choice,
        ///     and in a background job, which has no principal.
        ///     <code>
        ///     Ui.Select.Bind(...).Hidden(!Current.MayChooseTenant)
        ///     </code>
        /// </remarks>
        public static bool MayChooseTenant =>
            Current.Principal is { Identity.IsAuthenticated: true } principal
            && Db.ScopeServices?.GetService(typeof(ITenantChoiceRules)) is ITenantChoiceRules rules
            && rules.MayChoose(principal);

        /// <summary>
        ///     Makes <paramref name="userId" /> the current user until the returned scope is disposed.
        /// </summary>
        /// <param name="userId">The user to work for, or <see langword="null" /> to work for nobody.</param>
        /// <returns>A scope that restores the previous user.</returns>
        /// <remarks>
        ///     What a background job does before running its handler, and what a test does instead of signing
        ///     somebody in. It wins over the signed-in principal, and it changes the user — <c>User.Current</c> — only,
        ///     never <c>Current.Principal</c>.
        /// </remarks>
        public static IDisposable UseUser(Guid? userId) => new Scope<UserScope>(AmbientUser, new UserScope(userId));

        /// <summary>
        ///     Makes <paramref name="principal" /> the signed-in principal until the returned scope is disposed.
        /// </summary>
        /// <param name="principal">Who is signed in: their claims, roles and tenant.</param>
        /// <returns>A scope that restores the previous principal.</returns>
        /// <remarks>
        ///     What a test does to run as somebody signed in, with no session or request around it. It wins over the
        ///     principal of the session or request in flight, and everything read from a principal reads this one —
        ///     <c>Current.Principal</c>, <c>Current.Claim</c>, <c>Current.IsInRole</c>, <c>User.Current</c> from its
        ///     <see cref="ClaimTypes.NameIdentifier" />, and the tenant its <c>rask:tenant</c> claim names — the same way
        ///     a request's principal is read. <c>Current.UseUser</c> and <c>Tenant.Use</c> still win over it:
        ///     <code>
        ///     using var signedIn = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity(
        ///         [new Claim(ClaimTypes.NameIdentifier, ada.ToString()), new Claim(Tenant.ClaimType, acme.ToString())], "Test")));
        ///     </code>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="principal" /> is null.</exception>
        public static IDisposable UsePrincipal(ClaimsPrincipal principal)
        {
            ArgumentNullException.ThrowIfNull(principal);
            return new Scope<ClaimsPrincipal>(AmbientPrincipal, principal);
        }
    }

    /// <summary>The user <c>Current.UseUser</c> opened in this flow, as an opaque value, or null.</summary>
    internal static object? HeldUser => AmbientUser.Value;

    /// <summary>
    ///     Makes <paramref name="user" /> (from <see cref="HeldUser" />) and <paramref name="principal" /> the flow's
    ///     explicit user and principal until disposed, or <see langword="null" /> when they already are.
    /// </summary>
    internal static IDisposable? ActAs(object? user, ClaimsPrincipal? principal)
    {
        var named = user as UserScope;
        return ReferenceEquals(AmbientUser.Value, named) && ReferenceEquals(AmbientPrincipal.Value, principal)
            ? null
            : new Acting(named, principal);
    }

    /// <summary>The principal <c>Current.UsePrincipal</c> opened in this flow, or null.</summary>
    internal static ClaimsPrincipal? ExplicitPrincipal => AmbientPrincipal.Value;

    /// <summary>
    ///     Whether the work in flight runs signed in as nobody (<see cref="RunFor" /> with no principal): then
    ///     <c>Current.Principal</c> is null, whatever the flow that started it or a test's database holds.
    /// </summary>
    internal static bool SignedInAsNobody => ReferenceEquals(AmbientPrincipal.Value, NoPrincipal);

    /// <summary>
    ///     Makes the work in flight run for <paramref name="userId" />, signed in as <paramref name="principal" /> — or as
    ///     nobody when it is null — until disposed: what a background job and a durable handler do before their handler.
    /// </summary>
    /// <remarks>
    ///     Both are set outright, so nothing of the flow that runs the work reaches it: neither a user nor a principal a
    ///     test opened before it started the processor, nor the one its database signed in (<c>await User.SignIn</c>).
    ///     Work enqueued by nobody runs for nobody, with no principal — <c>Current.IsInRole</c> false, an
    ///     <c>[Authorize]</c> refused.
    /// </remarks>
    internal static IDisposable RunFor(Guid? userId, ClaimsPrincipal? principal) =>
        new Acting(new UserScope(userId), principal ?? NoPrincipal);

    /// <summary>
    ///     The user the work in flight is for, as the <see cref="Guid" /> the framework carries it in — the one the
    ///     framework's own rows record, whatever type the app's user is keyed by.
    /// </summary>
    internal static Guid? Id => UserIdIn(Db.ScopeServices);

    /// <summary><see cref="Id" />, with <paramref name="scope" /> standing for the scope <see cref="Db.UseScope" /> opened.</summary>
    /// <param name="scope">The scope whose principal answers.</param>
    /// <param name="claims">The principal's claims as read ahead, or null to read them now.</param>
    internal static Guid? UserIdIn(IServiceProvider? scope, PrincipalClaims? claims = null)
    {
        if (AmbientUser.Value is { } explicitUser)
        {
            return explicitUser.UserId;
        }

        return claims is not null ? claims.UserId : ClaimedGuid(scope, ClaimTypes.NameIdentifier);
    }

    internal static Guid? ClaimedGuid(IServiceProvider? scope, string claimType) =>
        FromClaim(Db.PrincipalIn(scope)?.FindFirst(claimType)?.Value, NumberedFor(claimType));

    /// <summary>The user a <see cref="ClaimTypes.NameIdentifier" /> claim's value names, or null when it names none.</summary>
    /// <param name="value">The claim's value.</param>
    internal static Guid? FromClaim(string? value) => FromClaim(value, CurrentRows.NumberedUser);

    /// <summary>
    ///     The <see cref="Guid" /> a claim's value names: a <see cref="Guid" /> written out, or — only when
    ///     <paramref name="numbered" /> — a number written out, carried as <see cref="TenantNumber" /> carries one.
    /// </summary>
    /// <param name="value">The claim's value.</param>
    /// <param name="numbered">Whether the aggregate the claim names is keyed by an int or a long.</param>
    /// <remarks>
    ///     Gated on the key type, so an app whose users are Guids keeps reading a numeric claim as nobody rather
    ///     than as a Guid no row of its holds.
    /// </remarks>
    internal static Guid? FromClaim(string? value, bool numbered)
    {
        if (Guid.TryParse(value, out var id))
        {
            return id;
        }

        return numbered && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? TenantNumber.ToGuid(number)
            : null;
    }

    /// <summary>
    ///     <paramref name="userId" /> as a <see cref="ClaimTypes.NameIdentifier" /> claim writes it: the number,
    ///     for an app whose users are numbered, and the <see cref="Guid" /> otherwise.
    /// </summary>
    internal static string ToClaim(Guid userId) =>
        CurrentRows.NumberedUser && TenantNumber.TryRead(userId, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : userId.ToString();

    private static bool NumberedFor(string claimType) =>
        string.Equals(claimType, TenantInFlight.ClaimType, StringComparison.Ordinal)
            ? CurrentRows.NumberedTenant
            : string.Equals(claimType, ClaimTypes.NameIdentifier, StringComparison.Ordinal) && CurrentRows.NumberedUser;

    private sealed record UserScope(Guid? UserId);

    // Both explicit slots set at once, and both put back on dispose: what ActAs opens.
    private sealed class Acting : IDisposable
    {
        private readonly UserScope? _user;
        private readonly ClaimsPrincipal? _principal;
        private bool _disposed;

        internal Acting(UserScope? user, ClaimsPrincipal? principal)
        {
            (_user, _principal) = (AmbientUser.Value, AmbientPrincipal.Value);
            (AmbientUser.Value, AmbientPrincipal.Value) = (user, principal);
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                (AmbientUser.Value, AmbientPrincipal.Value) = (_user, _principal);
            }
        }
    }

    // One value of one flow's slot, until disposed: what UseUser and UsePrincipal open, each over its own slot.
    private sealed class Scope<T> : IDisposable
        where T : class
    {
        private readonly AsyncLocal<T?> _slot;
        private readonly T? _previous;
        private bool _disposed;

        internal Scope(AsyncLocal<T?> slot, T value)
        {
            _slot = slot;
            _previous = slot.Value;
            slot.Value = value;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _slot.Value = _previous;
            }
        }
    }
}
