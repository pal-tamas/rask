using System.Security.Claims;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Rask.Core.Globalization;
using Rask.Data;
using Rask.Hosting.Shared;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
/// Register, check a password, reset and confirm — against the app's own <typeparamref name="TUser" /> aggregate.
/// </summary>
/// <remarks>
/// <para>
/// It stops at producing a <see cref="ClaimsPrincipal"/> and never issues a session, because the two callers issue one
/// differently and both are correct: a component handler on the Server host has no <c>HttpContext</c> to write a cookie on
/// and goes through the host's <c>IAuthSignIn</c> ticket relay, while the <c>/api/auth</c> endpoints call
/// <c>HttpContext.SignInAsync</c> directly. Both end on the cookie handler, which is where the <see cref="Session" /> row is
/// started (<see cref="AuthCookieEvents" />).
/// </para>
/// <para>
/// Sign-in and recovery never tell a caller whether an address has an account: an unknown address costs a password check
/// anyway, a reset request answers the same for every address, and "confirm your email" is only said after the right
/// password. <b>Registration does, unless <see cref="AuthOptions.RequireConfirmedEmail" /> is on.</b> With the gate off a new
/// account is signed in on the spot, so "that address is taken" cannot be made to look like it; the throttle slows a list
/// being walked and does not stop it. With the gate on, both answers are "confirm your email" and the owner is told by mail.
/// </para>
/// </remarks>
/// <typeparam name="TUser">The application's user aggregate.</typeparam>
/// <typeparam name="TKey">Its key: a Guid, an int, a long, a typed id over one of them, or a string holding a Guid.</typeparam>
internal sealed partial class AccountService<TUser, TKey>(
    IAuthContexts contexts,
    IInstanceClaimStore claims,
    FirstRunToken firstRun,
    AuthMail mail,
    AuthOptions options,
    PasswordHasher hasher,
    AuthTokens tokens,
    AuthThrottle throttle,
    PasskeyChallenges challenges,
    PasskeySite site,
    IAuthSessions sessions,
    AccountSlowdown slowdown,
    PasswordResetQueue resets,
    TimeProvider clock,
    ILogger<AccountService<TUser, TKey>> logger) : IAccountFlows
    where TUser : Aggregate<TKey>, IAccount, new()
    where TKey : notnull
{
    // Said for every name alike, so it tells nobody which names have an account.
    private const string NoAddress =
        "Accounts here sign in with a name and have no address, so there is nowhere to send a link.";
    private const string SignInPurpose = "sign-in";
    private const string RegisterPurpose = "register";
    private const string ResetPurpose = "reset";
    private const string PasskeyThrottlePurpose = "passkey";
    private const string RegistrationClosed = "This app does not take sign-ups: an administrator creates accounts.";

    public Task<AccountOutcome> RegisterAsync(
        string email,
        string password,
        string? firstRunToken,
        string? client,
        CancellationToken cancellationToken = default) =>
        RegisterAsync(email, password, firstRunToken, client, apply: null, cancellationToken);

    /// <summary>Registers, applying <paramref name="apply" /> to the new user before it is saved.</summary>
    public async Task<AccountOutcome> RegisterAsync(
        string email,
        string password,
        string? firstRunToken,
        string? client,
        Action<TUser>? apply,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);

        var throttleKey = AuthThrottle.Key(RegisterPurpose, "", client);
        using var attempt = throttle.Check(throttleKey);
        if (attempt.IsThrottled)
        {
            return Fail(AuthError.TooManyAttempts);
        }

        if (await IsClosedToAsync(cancellationToken).ConfigureAwait(false))
        {
            return Fail(AuthError.NotAllowed, RegistrationClosed);
        }

        // What the reader can put right in the fields first, and the token last: told of the token, they look in a log.
        if (FieldProblem(email, password) is { } fields)
        {
            return new AccountOutcome(fields, null);
        }

        if (await IsWithoutItsTokenAsync(firstRunToken, attempt, cancellationToken).ConfigureAwait(false))
        {
            return Fail(AuthError.FirstRunTokenRequired);
        }

        var normalized = AccountName<TUser, TKey>.Normalize(email);

        // Asked before this account is saved, so the instance is unclaimed only while it has no account at all: two first
        // registrations both find it so and the claim's key keeps one, and an app whose accounts came before Rask.Auth
        // (no claim row) never hands the administrator role to a newcomer.
        var mayClaim = options.FirstUserIsAdmin && !await claims.IsClaimedAsync(cancellationToken).ConfigureAwait(false);

        var user = new TUser();
        user.Register(AccountName<TUser, TKey>.IsEmail ? normalized : "", hasher.Hash(password));
        apply?.Invoke(user);

        if (options.RequireConfirmedEmail && !CountAgainstAddress(normalized, client))
        {
            return Fail(AuthError.TooManyAttempts);
        }

        if (!await InsertAsync(user, normalized, cancellationToken).ConfigureAwait(false))
        {
            return await TakenAsync(normalized, attempt, cancellationToken).ConfigureAwait(false);
        }

        if (!await GrantRoleAsync(user, mayClaim, cancellationToken).ConfigureAwait(false)
            && options.Registration == Registration.Closed)
        {
            // Two claims of an unclaimed, closed instance raced and this one lost: it was let in only to claim it.
            await ForgetAsync(user, cancellationToken).ConfigureAwait(false);
            return Fail(AuthError.NotAllowed, RegistrationClosed);
        }

        return await WelcomeAsync(user, normalized, cancellationToken).ConfigureAwait(false);
    }

    // Behind the confirmation gate a taken address and a new one get the same answer, so they have to cost the same
    // too — and a taken one mails its owner. Counted per ADDRESS and client, the way a reset is: a client that keeps
    // asking about one address is stopped whether or not it has an account, while an office behind one address is
    // not told to wait after its fifth new colleague. False once that client has asked about it too often.
    private bool CountAgainstAddress(string normalized, string? client)
    {
        using var perAddress = throttle.Begin(AuthThrottle.Key(RegisterPurpose, normalized, client));
        if (perAddress.IsThrottled)
        {
            return false;
        }

        perAddress.Fail();
        return true;
    }

    // The address already has an account. Said plainly where a new account would have been signed in — the two cannot be
    // made to look alike — and answered exactly as a new account is where it would only have been asked to confirm.
    private async Task<AccountOutcome> TakenAsync(
        string normalized, AuthThrottle.Attempt attempt, CancellationToken cancellationToken)
    {
        if (!options.RequireConfirmedEmail)
        {
            attempt.Fail();
            return Fail(AuthError.DuplicateAccount);
        }

        // The owner hears about it; whoever asked learns nothing. A send that fails is the mailer's to log.
        await mail.SendAlreadyRegisteredAsync(normalized, cancellationToken).ConfigureAwait(false);
        return Fail(AuthError.EmailNotConfirmed);
    }

    // Mails the confirmation link, then signs the new account in — unless the gate says it has to be proved first.
    private async Task<AccountOutcome> WelcomeAsync(TUser user, string name, CancellationToken cancellationToken)
    {
        // Sent whether or not RequireConfirmedEmail is on. With the gate off it is an invitation rather than a barrier — and an
        // app that turns the gate on later finds its existing accounts already confirmed, instead of locking all of them out.
        // An account that signs in by name has no address to send it to.
        if (AccountName<TUser, TKey>.IsEmail)
        {
            await mail
                .SendConfirmationAsync(
                    user.Email, AccountNumber.Text(user.AccountId), tokens.ForConfirmation(user, options.TokenLifetime), cancellationToken)
                .ConfigureAwait(false);
        }

        // The account exists, but with the gate on nobody is signed in to it until the address is proved: otherwise
        // registering would be a way round the very check sign-in makes.
        if (options.RequireConfirmedEmail && !user.IsEmailConfirmed)
        {
            return Fail(AuthError.EmailNotConfirmed);
        }

        return new AccountOutcome(AuthResult.Success, AuthPrincipal.For(user, name));
    }

    // Saves the new user. False when the address already has an account.
    private async Task<bool> InsertAsync(TUser user, string normalized, CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // A deleted user still holds its address, so it cannot be registered again under someone else.
            if (await db.Set<TUser>()
                    .IgnoreQueryFilters()
                    .AnyAsync(AccountName<TUser, TKey>.Is(db, normalized), cancellationToken)
                    .ConfigureAwait(false))
            {
                return false;
            }

            db.Add(user);
            AccountName<TUser, TKey>.Write(db, user, normalized);

            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException)
            {
                // Two registrations for one address arrived together and the unique index kept one.
                return false;
            }
        }

        return true;
    }

    // What the name and the password are refused with, asked of nothing but what was typed.
    private AuthResult? FieldProblem(string email, string password) =>
        AccountChecks.NameProblem<TUser, TKey>(email)
        ?? (PasswordProblem(password) is { } problem ? AuthResult.Fail(AuthError.WeakPassword, problem) : null);

    // Nobody registers into an unclaimed instance without its token.
    private async Task<bool> IsWithoutItsTokenAsync(
        string? firstRunToken, AuthThrottle.Attempt attempt, CancellationToken cancellationToken)
    {
        // The gate applies only while the instance is unclaimed. Asking the database rather than the in-memory token means
        // a restart cannot re-open the window on an app that already has accounts. The token is compared FIRST: the winner of
        // the claim clears it only after the claim is saved, so a token that stopped matching mid-race is always followed by a
        // claimed instance — asked the other way round, a racer could see "unclaimed", then a cleared token, and be refused (#1143).
        if (options.FirstUserIsAdmin
            && options.RequireFirstRunToken
            && !firstRun.Matches(firstRunToken)
            && !await claims.IsClaimedAsync(cancellationToken).ConfigureAwait(false))
        {
            attempt.Fail();
            return true;
        }

        return false;
    }

    // Closed registration still takes the one claim of an instance nobody has claimed, so a fresh deployment can make its
    // administrator.
    private async Task<bool> IsClosedToAsync(CancellationToken cancellationToken) =>
        options.Registration == Registration.Closed
        && (!options.FirstUserIsAdmin || await claims.IsClaimedAsync(cancellationToken).ConfigureAwait(false));

    // Removes, for good, an account that should never have been made: no session and no role points at it yet.
    private async Task ForgetAsync(TUser user, CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            await db.Set<TUser>()
                .IgnoreQueryFilters()
                .Where(AccountKey<TKey>.Is<TUser>(user.AccountId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // Whether this account won the claim, and so is the administrator. Only one that found the instance unclaimed tries.
    private async Task<bool> GrantRoleAsync(TUser user, bool mayClaim, CancellationToken cancellationToken)
    {
        // Winning the claim is what makes this account the administrator, and only one caller can win it — the row's primary
        // key is a constant. A loser is not an error: it is the second person to register, and they get the ordinary role.
        var isAdmin = mayClaim
                      && await claims.TryClaimAsync(user.AccountId, cancellationToken).ConfigureAwait(false);

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            db.Attach(user);
            user.GrantRole(isAdmin ? Role.Admin : Role.User);
            user.Announce();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (isAdmin)
        {
            firstRun.Clear();
        }

        return isAdmin;
    }

    public async Task<AccountOutcome> ValidateAsync(
        string email, string password, string? client, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);

        // A client trying many accounts is held at ClientLimit failures a minute; an unknown client shares no bucket.
        using var fromClient = client is null ? null : throttle.Clients.Begin(AuthThrottle.Key(SignInPurpose, "", client));
        if (fromClient is { IsThrottled: true })
        {
            return Fail(AuthError.TooManyAttempts);
        }

        var account = AuthThrottle.Key(SignInPurpose, email, null);
        if (slowdown.DelayFor(account) is { Ticks: > 0 } wait)
        {
            await Task.Delay(wait, clock, cancellationToken).ConfigureAwait(false);
        }

        var outcome = await CheckSignInAsync(email, password, client, cancellationToken).ConfigureAwait(false);
        if (outcome.Result.Error == AuthError.InvalidCredentials)
        {
            fromClient?.Fail();
            slowdown.Failed(account);
        }
        else if (outcome.Principal is not null || outcome.Result.Error == AuthError.EmailNotConfirmed)
        {
            // The password was right: whoever else is guessing, the owner is not held up next time.
            slowdown.Succeeded(account);
        }

        return outcome;
    }

    private async Task<AccountOutcome> CheckSignInAsync(
        string email, string password, string? client, CancellationToken cancellationToken)
    {
        var throttleKey = AuthThrottle.Key(SignInPurpose, email, client);
        using var attempt = throttle.Begin(throttleKey);
        if (attempt.IsThrottled)
        {
            return Fail(AuthError.TooManyAttempts);
        }

        var normalized = AccountName<TUser, TKey>.Normalize(email);

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // Sign-in finds the user BEFORE it can know which tenant they are in, so this read — and only reads named
            // like it (AccountReach) — opens Tenant.Across(); everywhere else the accounts are the tenant in flight's.
            using var acrossTenants = AccountsAcross.For(AccountReach.SignIn);

            // TWO, not one. An address is unique WITHIN a tenant, so with tenants in play the same address can
            // belong to two accounts. FirstOrDefault over an unordered query would then sign somebody into whichever
            // row the database happened to return first, which is both non-deterministic and the wrong tenant half
            // the time.
            var candidates = await Named(db, normalized, cancellationToken).ConfigureAwait(false);

            if (candidates.Count > 1)
            {
                // Refused rather than resolved arbitrarily. Reported at Error because it is a configuration
                // problem the operator has to fix — an app with per-tenant addresses needs to say which tenant a
                // sign-in is for — and answered as ordinary invalid credentials so the response says nothing
                // about which addresses exist.
                AmbiguousTenantSignIn(logger);

                hasher.VerifyNothing(password);
                attempt.Fail();
                return Fail(AuthError.InvalidCredentials);
            }

            var user = candidates.Count == 1 ? candidates[0] : null;

            if (user is null)
            {
                // Hash anyway. Returning early on an unknown address makes the response measurably faster than one for a known
                // address, which turns this endpoint into an account-existence oracle.
                hasher.VerifyNothing(password);
                attempt.Fail();
                return Fail(AuthError.InvalidCredentials);
            }

            return await CheckPasswordAsync(db, user, password, attempt, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<AccountOutcome> CheckPasswordAsync(
        DbContext db, TUser user, string password, AuthThrottle.Attempt attempt, CancellationToken cancellationToken)
    {
        var check = hasher.Verify(user.Password.Encoded, password);
        if (check == PasswordCheck.Failed)
        {
            attempt.Fail();
            return Fail(AuthError.InvalidCredentials);
        }

        attempt.Succeed();

        if (check == PasswordCheck.SuccessRehashNeeded && hasher.Refuse(password) is null)
        {
            user.Rehash(hasher.Hash(password));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        // Checked AFTER the password, deliberately. Answering "confirm your email address" to a wrong password would tell
        // anybody who asked that the address has an account here.
        if (options.RequireConfirmedEmail && !user.IsEmailConfirmed)
        {
            return Fail(AuthError.EmailNotConfirmed);
        }

        if (await InArchivedTenantAsync(user, cancellationToken).ConfigureAwait(false))
        {
            return ArchivedAccount();
        }

        return new AccountOutcome(AuthResult.Success, AuthPrincipal.For(user, AccountName<TUser, TKey>.Of(db.Model, user)));
    }

    /// <summary>Emails a reset link, if that address has an account.</summary>
    /// <remarks>
    /// Reports success either way. An endpoint that answered differently for an address registered here than for one that
    /// is not would be a membership oracle anybody could walk a list through.
    /// </remarks>
    public async Task<AuthResult> SendPasswordResetAsync(
        string email, string? client, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        if (!AccountName<TUser, TKey>.IsEmail)
        {
            return AuthResult.Fail(AuthError.NotAllowed, NoAddress);
        }

        // Said out loud rather than swallowed. A reset that queues nothing looks exactly like one that worked, so an app with
        // no mail battery gets an error it can act on instead of a silence it cannot.
        if (!mail.IsConfigured)
        {
            return AuthResult.Fail(AuthError.MailNotConfigured);
        }

        var throttleKey = AuthThrottle.Key(ResetPurpose, email, client);
        using var attempt = throttle.Begin(throttleKey);
        if (attempt.IsThrottled)
        {
            return AuthResult.Fail(AuthError.TooManyAttempts);
        }

        attempt.Fail();

        var normalized = AccountCredentials.NormalizeEmail(email);

        // Looked up and mailed in the background, so every request answers at once whether the address has an account or
        // not. The origin is read now, from this request, for the link built there. With nowhere to point a link, there is
        // nothing to send either way.
        if (mail.LinkOrigin() is not { } origin || resets.TryQueue(new PasswordResetRequest(normalized, origin)))
        {
            return AuthResult.Success;
        }

        // No sender running, or its queue full: done here, as long for an address with no account as for one whose link
        // is built and queued — answered sooner, the time alone would say which addresses have an account.
        var started = clock.GetTimestamp();
        try
        {
            await QueueResetAsync(normalized, origin, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Until the floor has passed by the clock's own timestamp, not by one delay: a timer counts whole
            // milliseconds and may fire just short of the fraction it was asked for, which answered up to a millisecond
            // sooner. On the app's clock, so a test proves the floor without measuring wall time.
            while (options.ResetAnswerFloor - clock.GetElapsedTime(started) is { Ticks: > 0 } rest)
            {
                var wholeMilliseconds = TimeSpan.FromMilliseconds(Math.Ceiling(rest.TotalMilliseconds));
                await Task.Delay(wholeMilliseconds, clock, CancellationToken.None).ConfigureAwait(false);
            }
        }

        return AuthResult.Success;
    }

    /// <summary>Queues the reset email of the account at <paramref name="normalized" />, if there is one.</summary>
    internal async Task QueueResetAsync(string normalized, string origin, CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // Asked by an address, signed in to nothing: the link goes to that address, whichever tenant it is in.
            using var acrossTenants = AccountsAcross.For(AccountReach.ResetRequest);
            if (await db.Set<TUser>().AsNoTracking().FirstOrDefaultAsync(u => u.Email == normalized, cancellationToken)
                    .ConfigureAwait(false) is { } user)
            {
                var sent = await mail
                    .SendPasswordResetAsync(
                        user.Email, AccountNumber.Text(user.AccountId), tokens.ForReset(user, options.TokenLifetime), cancellationToken,
                        origin)
                    .ConfigureAwait(false);

                // Reported to the LOG, never to the caller (#1011): this branch is only reachable for an address that exists, so
                // answering differently here would make the page a membership oracle.
                if (!sent)
                {
                    ResetNotQueued(logger);
                }
            }
        }
    }

    /// <summary>Sets a new password from a token that arrived by email, and ends every session the user had.</summary>
    /// <remarks>
    /// If the reason for the reset was that somebody else had the password, their session ends here: its row is gone, so the
    /// next request, and the next dispatch on a live page, finds nobody signed in.
    /// </remarks>
    public async Task<AuthResult> ResetPasswordAsync(
        string userId, string token, string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (!AccountName<TUser, TKey>.IsEmail)
        {
            return AuthResult.Fail(AuthError.NotAllowed, NoAddress);
        }

        if (AccountNumber.Parse(userId) is not { } id)
        {
            return AuthResult.Fail(AuthError.InvalidToken);
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // The mailed token proves the holder; nobody is signed in, so no tenant is in flight to find the account in.
            using var acrossTenants = AccountsAcross.For(AccountReach.EmailedLink);
            if (await db.Set<TUser>().FirstOrDefaultAsync(AccountKey<TKey>.Is<TUser>(id), cancellationToken).ConfigureAwait(false)
                    is not { } user
                || !tokens.IsValidReset(user, token))
            {
                return AuthResult.Fail(AuthError.InvalidToken);
            }

            if (PasswordProblem(password) is { } problem)
            {
                return AuthResult.Fail(AuthError.WeakPassword, problem);
            }

            var now = Moment.At(clock.GetUtcNow());
            user.ResetPassword(hasher.Hash(password), now);

            // A completed reset is also a confirmation: holding this token proves what the confirmation link proves, that
            // somebody read mail sent to that address.
            user.ConfirmEmail(now);

            // A reset recovers the account, so it takes back every way in, not just the password: a passkey added by
            // whoever registered this address first, or by whoever knew the old password, would still sign them in.
            foreach (var passkey in await db.Set<Passkey>().Where(p => p.UserId == user.AccountId).ToListAsync(cancellationToken)
                         .ConfigureAwait(false))
            {
                passkey.Removed();
                db.Remove(passkey);
            }

            // Ended in the same save as the new password: saved apart, a failure between the two left the new password set
            // and whoever had the old one still signed in.
            await Session.EndAll(db, user.AccountId, except: null, now, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return AuthResult.Success;
        }
    }

    /// <summary>Marks an address confirmed from a token that arrived by email.</summary>
    public async Task<AuthResult> ConfirmEmailAsync(string userId, string token, CancellationToken cancellationToken = default)
    {
        if (!AccountName<TUser, TKey>.IsEmail)
        {
            return AuthResult.Fail(AuthError.NotAllowed, NoAddress);
        }

        if (AccountNumber.Parse(userId) is not { } id)
        {
            return AuthResult.Fail(AuthError.InvalidToken);
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // As a reset: the mailed token proves the holder, and the link is opened signed in to nothing.
            using var acrossTenants = AccountsAcross.For(AccountReach.EmailedLink);
            if (await db.Set<TUser>().FirstOrDefaultAsync(AccountKey<TKey>.Is<TUser>(id), cancellationToken).ConfigureAwait(false)
                is not { } user)
            {
                return AuthResult.Fail(AuthError.InvalidToken);
            }

            // A second arrival at the page — a reload, a Back, a link opened twice — should say the address is confirmed, not
            // that the link did not work (#1013). Only to the holder of a link that confirmed it, though: answered for any
            // token, it told whoever had an account's id whether that account had confirmed its address.
            if (user.IsEmailConfirmed)
            {
                return AuthResult.Fail(
                    tokens.ConfirmedWith(user, token) ? AuthError.EmailAlreadyConfirmed : AuthError.InvalidToken);
            }

            if (!tokens.IsValidConfirmation(user, token))
            {
                return AuthResult.Fail(AuthError.InvalidToken);
            }

            user.ConfirmEmail(Moment.At(clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return AuthResult.Success;
        }
    }

    public Task<int> SignOutOtherDevicesAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
        AuthPrincipal.UserId(principal) is { } userId && AuthPrincipal.SessionId(principal) is { } sessionId
            ? sessions.EndAllAsync(userId, sessionId, cancellationToken)
            : Task.FromResult(0);

    public Task<int> SignOutEverywhereAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
        AuthPrincipal.UserId(principal) is { } userId
            ? sessions.EndAllAsync(userId, cancellationToken: cancellationToken)
            : Task.FromResult(0);

    public async Task<AuthResult> ActInTenantAsync(
        ClaimsPrincipal principal, Guid? tenant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);

        if (tenant is { } named && !TenantChoosing.IsTenant(named))
        {
            return AuthResult.Fail(AuthError.NotAllowed, "That is not a tenant: Guid.Empty and Guid.AllBitsSet are reserved.");
        }

        if (AuthPrincipal.UserId(principal) is not { } userId || AuthPrincipal.SessionId(principal) is not { } sessionId)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        // The row decides, not the principal: a role taken away a moment ago is not one this user still holds.
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // Their own row, by the id their principal carries: an administrator of no tenant, maybe acting in one now.
            using var acrossTenants = AccountsAcross.For(AccountReach.OwnAccount);
            var user = await db.Set<TUser>().AsNoTracking()
                .FirstOrDefaultAsync(AccountKey<TKey>.Is<TUser>(userId), cancellationToken)
                .ConfigureAwait(false);

            if (user is null || !TenantChoice.MayChoose(user, options))
            {
                return AuthResult.Fail(AuthError.NotAllowed);
            }
        }

        // Asked only of somebody who may choose, so nobody else learns which tenants exist.
        if (tenant is { } chosen && !await TenantChoice.ExistsAsync(chosen, cancellationToken).ConfigureAwait(false))
        {
            return TenantChoice.Unknown;
        }

        return await sessions.ActInTenantAsync(sessionId, tenant, cancellationToken).ConfigureAwait(false)
            ? AuthResult.Success
            : AuthResult.Fail(AuthError.NotAllowed);
    }

    /// <summary>Starts adding a passkey: the options the browser needs, and the sealed challenge it posts back.</summary>
    public async Task<PasskeyCreationChallenge?> BeginAddPasskeyAsync(
        Guid userId, string? origin, CancellationToken cancellationToken = default)
    {
        // An account that signs in by name has no address to confirm, which is what a passkey is gated on below.
        if (!options.Passkeys || !AccountName<TUser, TKey>.IsEmail)
        {
            return null;
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // The signed-in user's own account (the endpoint passes their principal's id), in whatever tenant they act.
            using var acrossTenants = AccountsAcross.For(AccountReach.OwnAccount);
            if (await db.Set<TUser>().AsNoTracking().FirstOrDefaultAsync(AccountKey<TKey>.Is<TUser>(userId), cancellationToken)
                    .ConfigureAwait(false) is not { } user
                || !user.IsEmailConfirmed)
            {
                // An unconfirmed address may not be this user's at all: a passkey added now would outlive the real owner
                // taking the account back.
                return null;
            }

            // What the account already has, so the authenticator says "you already have a passkey here" instead of quietly
            // making a second one for the same device.
            var existing = await db.Set<Passkey>()
                .AsNoTracking()
                .Where(p => p.UserId == userId)
                .Select(p => p.CredentialId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            var challenge = PasskeyChallenges.NewChallenge();

            return new PasskeyCreationChallenge(
                challenges.Issue(PasskeyPurpose.Create, userId, challenge),
                WebEncoders.Base64UrlEncode(challenge),
                site.RelyingPartyId(origin),
                site.Name,

                // The account id as the user handle, never the address: it is stored on the authenticator, where anyone
                // holding the device may read it, and an id tells them nothing they did not already have.
                WebEncoders.Base64UrlEncode(userId.ToByteArray()),
                user.Email,
                user.Email,
                [.. existing.Select(WebEncoders.Base64UrlEncode)],
                (int)PasskeyChallenges.Lifetime.TotalMilliseconds);
        }
    }

    public async Task<AuthError> PasskeyRefusalAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!AccountName<TUser, TKey>.IsEmail)
        {
            return AuthError.NotAllowed;
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // As BeginAddPasskeyAsync: the signed-in user's own account.
            using var acrossTenants = AccountsAcross.For(AccountReach.OwnAccount);
            var confirmed = await db.Set<TUser>().AsNoTracking()
                .Where(AccountKey<TKey>.Is<TUser>(userId))
                .AnyAsync(u => u.EmailConfirmedAt != null, cancellationToken)
                .ConfigureAwait(false);

            return options.Passkeys && !confirmed ? AuthError.EmailNotConfirmed : AuthError.NotAllowed;
        }
    }

    /// <summary>Verifies a created passkey and stores it against the account that asked for it.</summary>
    public async Task<AuthResult> CompleteAddPasskeyAsync(
        Guid userId, PasskeyRegistrationRequest request, string? origin, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!options.Passkeys)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        // The challenge says which account asked. A state issued to somebody else is not a way into this one.
        if (challenges.Redeem(request.State, PasskeyPurpose.Create, out var owner) is not { } challenge
            || owner != userId)
        {
            return AuthResult.Fail(AuthError.InvalidToken);
        }

        if (PasskeyVerifier.VerifyRegistration(request, site.Ceremony(origin, challenge), out var failure)
            is not { } verified)
        {
            PasskeyRegistrationRefused(logger, failure);
            return AuthResult.Fail(AuthError.PasskeyRejected, "That passkey could not be verified.");
        }

        return await StorePasskeyAsync(userId, request, verified, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AuthResult> StorePasskeyAsync(
        Guid userId, PasskeyRegistrationRequest request, PasskeyRegistration verified, CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var credentialId = verified.CredentialId;
            var taken = await db.Set<Passkey>()
                .IgnoreQueryFilters()
                .AnyAsync(p => p.CredentialId == credentialId, cancellationToken)
                .ConfigureAwait(false);

            if (taken)
            {
                return AuthResult.Fail(AuthError.PasskeyRejected, "That passkey is already on an account.");
            }

            var passkey = Passkey.Register(
                userId,
                request.Name,
                credentialId,
                verified.PublicKey,
                verified.Algorithm,
                verified.SignCount,
                verified.BackedUp,
                JoinTransports(request.Transports),
                Moment.At(clock.GetUtcNow()));

            db.Add(passkey);

            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException)
            {
                // Two registrations of one credential arrived together and the unique index kept one.
                return AuthResult.Fail(AuthError.PasskeyRejected, "That passkey is already on an account.");
            }

            return AuthResult.Success;
        }
    }

    /// <summary>Starts a passkey sign-in. Discoverable: nothing about any account leaves the server.</summary>
    public PasskeyRequestChallenge? BeginPasskeySignIn(string? origin)
    {
        if (!options.Passkeys)
        {
            return null;
        }

        var challenge = PasskeyChallenges.NewChallenge();

        return new PasskeyRequestChallenge(
            challenges.Issue(PasskeyPurpose.Get, Guid.Empty, challenge),
            WebEncoders.Base64UrlEncode(challenge),
            site.RelyingPartyId(origin),
            (int)PasskeyChallenges.Lifetime.TotalMilliseconds);
    }

    /// <summary>Verifies a signed challenge and produces the principal for the account that signed it.</summary>
    /// <remarks>
    /// Every failure answers <see cref="AuthError.InvalidCredentials" />, exactly as a wrong password does. Anybody can
    /// reach this endpoint, so "no such credential" and "that signature is wrong" have to be one answer.
    /// </remarks>
    public async Task<AccountOutcome> CompletePasskeySignInAsync(
        PasskeyLoginRequest request, string? origin, string? client, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!options.Passkeys)
        {
            return Fail(AuthError.NotAllowed);
        }

        var throttleKey = AuthThrottle.Key(PasskeyThrottlePurpose, "", client);
        using var attempt = throttle.Check(throttleKey);
        if (attempt.IsThrottled)
        {
            return Fail(AuthError.TooManyAttempts);
        }

        if (challenges.Redeem(request.State, PasskeyPurpose.Get, out _) is not { } challenge)
        {
            attempt.Fail();
            return Fail(AuthError.InvalidCredentials);
        }

        byte[] credentialId;
        try
        {
            credentialId = WebEncoders.Base64UrlDecode(request.RawId);
        }
        catch (FormatException)
        {
            attempt.Fail();
            return Fail(AuthError.InvalidCredentials);
        }

        return await SignInWithPasskeyAsync(
                request, credentialId, site.Ceremony(origin, challenge), attempt, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<AccountOutcome> SignInWithPasskeyAsync(
        PasskeyLoginRequest request,
        byte[] credentialId,
        PasskeyCeremony ceremony,
        AuthThrottle.Attempt attempt,
        CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // Sign-in by a passkey: the credential names its account, and the account says its tenant.
            using var acrossTenants = AccountsAcross.For(AccountReach.SignIn);
            var passkey = await db.Set<Passkey>()
                .FirstOrDefaultAsync(p => p.CredentialId == credentialId, cancellationToken)
                .ConfigureAwait(false);

            // Removed by the release before this one, which still soft-deletes while both run (OverlapSoftDelete).
            if (passkey is not null && await OverlapSoftDelete.IsStampedAsync<Passkey>(db, passkey.Id, cancellationToken).ConfigureAwait(false))
            {
                passkey = null;
            }

            if (passkey is null)
            {
                PasskeySignInRefused(logger, "no such credential");
                attempt.Fail();
                return Fail(AuthError.InvalidCredentials);
            }

            if (PasskeyVerifier.VerifyAssertion(request, ceremony, passkey, out var failure)
                is not { } verified)
            {
                PasskeySignInRefused(logger, failure);
                attempt.Fail();
                return Fail(AuthError.InvalidCredentials);
            }

            if (await db.Set<TUser>().FirstOrDefaultAsync(AccountKey<TKey>.Is<TUser>(passkey.UserId), cancellationToken)
                    .ConfigureAwait(false) is not { } user)
            {
                attempt.Fail();
                return Fail(AuthError.InvalidCredentials);
            }

            attempt.Succeed();

            if (options.RequireConfirmedEmail && !user.IsEmailConfirmed)
            {
                return Fail(AuthError.EmailNotConfirmed);
            }

            if (await InArchivedTenantAsync(user, cancellationToken).ConfigureAwait(false))
            {
                return ArchivedAccount();
            }

            passkey.Used(verified.SignCount, Moment.At(clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new AccountOutcome(AuthResult.Success, AuthPrincipal.For(user, AccountName<TUser, TKey>.Of(db.Model, user)));
        }
    }

    /// <summary>Removes one of an account's passkeys. It stops signing anybody in at once.</summary>
    public async Task<AuthResult> RemovePasskeyAsync(
        Guid userId, Guid passkeyId, CancellationToken cancellationToken = default)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // Scoped to the caller's own account, so an id guessed from somewhere else removes nothing.
            if (await db.Set<Passkey>()
                    .FirstOrDefaultAsync(p => p.Id == passkeyId && p.UserId == userId, cancellationToken)
                    .ConfigureAwait(false) is not { } passkey)
            {
                return AuthResult.Fail(AuthError.PasskeyRejected, "That passkey is not on this account.");
            }

            passkey.Removed();
            db.Remove(passkey);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return AuthResult.Success;
        }
    }

    private static string? JoinTransports(IReadOnlyList<string>? transports) =>
        transports is { Count: > 0 } ? string.Join(',', transports) : null;

    private string? PasswordProblem(string password) => AccountChecks.PasswordProblem(password, options, hasher);

    private static AccountOutcome Fail(AuthError error, string? message = null) => new(AuthResult.Fail(error, message), null);

    /// <summary>
    ///     The accounts the sign-in finds by <paramref name="normalized" />, two at most (see the sign-in for why two). Its
    ///     own method, so the start compiles the same query before anybody signs in (<see cref="AuthWarmUp{TContext, TUser, TKey}" />).
    ///     The caller has opened <c>AccountsAcross.For(AccountReach.SignIn)</c>.
    /// </summary>
    internal static Task<List<TUser>> Named(DbContext db, string normalized, CancellationToken cancellationToken) =>
        db.Set<TUser>()
            .Where(AccountName<TUser, TKey>.Is(db, normalized))
            .OrderBy(u => u.Id)
            .Take(2)
            .ToListAsync(cancellationToken);

    // Its tenant archived, nobody of it signs in; an administrator, who belongs to none, still does.
    private static async ValueTask<bool> InArchivedTenantAsync(TUser user, CancellationToken cancellationToken) =>
        user.CarriedTenant is { } tenant && await CurrentRows.TenantArchivedAsync(tenant, cancellationToken).ConfigureAwait(false);

    private static AccountOutcome ArchivedAccount() =>
        Fail(AuthError.AccountArchived, RaskStrings.Get(RaskString.TenantArchived, "The account is archived."));

    [LoggerMessage(Level = LogLevel.Error, Message =
        "Sign-in for an address held by more than one tenant was refused. Rask cannot tell which " +
        "account was meant, so it signs in neither.")]
    private static partial void AmbiguousTenantSignIn(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message =
        "A password reset could not be queued for a registered address. The caller was told the same thing "
        + "every caller is told, so this line is the only place it appears. The usual cause is a mail battery "
        + "whose tables are not in the DbContext model.")]
    private static partial void ResetNotQueued(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "A passkey registration was refused: {Failure}.")]
    private static partial void PasskeyRegistrationRefused(ILogger logger, string? failure);

    [LoggerMessage(Level = LogLevel.Debug, Message = "A passkey sign-in was refused: {Failure}.")]
    private static partial void PasskeySignInRefused(ILogger logger, string? failure);
}
