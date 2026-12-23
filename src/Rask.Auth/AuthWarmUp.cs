using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
///     The reads a signed-in visit and a sign-in run first, run once at start (<see cref="IWarmUp" />): the session a
///     page is resumed by, on every request and attach, and the account the sign-in looks up by its name. Each compiles
///     its query the first time it runs, which was the first person's to pay after every deploy. And the cookie a sign-in
///     writes, sealed once for nobody: its options are built and its format made the first time one is written.
/// </summary>
/// <remarks>
///     Only over a database that has its schema (<see cref="StoreSchema" />): an E2E host makes it after it starts. Both
///     read for what nobody has, a session id just made and an address no account can have, so they find nothing and
///     write nothing.
/// </remarks>
internal sealed class AuthWarmUp<TContext, TUser, TKey>(
    IDbContextFactory<TContext> contexts,
    IAuthContexts accounts,
    IAuthSessions sessions,
    IOptionsMonitor<CookieAuthenticationOptions> cookies) : IWarmUp
    where TContext : DbContext
    where TUser : Aggregate<TKey>, IAccount, new()
    where TKey : notnull
{
    // An address no account can have: .invalid is reserved for exactly this (RFC 2606).
    private const string Nobody = "warm-up@rask.invalid";

    public string Name => "the sign-in and session reads";

    public async Task WarmUp(CancellationToken cancellationToken)
    {
        // Needs no database: sealed and thrown away.
        const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var cookie = cookies.Get(Scheme).TicketDataFormat;
        cookie.Unprotect(cookie.Protect(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(Scheme)), Scheme)));

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!await StoreSchema.IsMade(db, cancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        _ = await sessions.ResumeAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(false);

        var signIn = await accounts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (signIn.ConfigureAwait(false))
        {
            using var acrossTenants = AccountsAcross.For(AccountReach.SignIn);
            _ = await AccountService<TUser, TKey>.Named(signIn, AccountName<TUser, TKey>.Normalize(Nobody), cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
