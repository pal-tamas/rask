using System.ComponentModel;
using Microsoft.AspNetCore.Authorization;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
/// The run of the entries the build generates onto the app's user — <c>await User.Create(request)</c>,
/// <c>await User.Update(id, request)</c>, <c>await User.Delete(id)</c> — so an app writes its
/// accounts as it writes any aggregate and never calls <see cref="Accounts" /> itself.
/// </summary>
/// <remarks>
/// <para>
/// Called by generated code, which lives in the application's assembly. Not an API to write against: call the entry on
/// the user.
/// </para>
/// <para>
/// Each one asks its write's <c>[Authorize]</c> first, then does what <see cref="Accounts" /> does — the administrator,
/// the tenant in flight, the name and password policy, the sign-ins a new password ends — and answers a refusal as
/// every entry does: a taken or malformed name an <see cref="UnprocessableContent" /> under <c>Name</c>, a refused
/// password one under <c>Password</c>, an account it may not reach a <see cref="NotFound" />.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class AccountEntries
{
    private const string NameField = "Name";
    private const string PasswordField = "Password";

    // The sessions a new password ends are rows of their own; the account and they commit together or not at all.
    private const string Together = "An account and the sign-ins its new password ends are only valid together";

    /// <summary>
    /// Creates an account in the tenant in flight from its request, and hands it back.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Create</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="read">
    /// Reads the request, once the rule let it through: what the account signs in with — the address, or the
    /// <c>[SignInName]</c> name — its password, held only long enough to hash it, and what sets the app's own columns on the
    /// new user, or null when it has none.
    /// </param>
    /// <param name="cancellationToken">Cancels the save; unset, the work this call belongs to does.</param>
    /// <returns>The saved user.</returns>
    /// <exception cref="UnprocessableContent">The name is taken or malformed (<c>Name</c>), or the password is refused (<c>Password</c>).</exception>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    public static async Task<TUser> Create<TUser, TKey>(
        IAuthorizeData[]? rule,
        Func<Task<(string Name, string Password, Action<TUser>? Apply)>> read,
        CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(read);
        WriteAuthorization.DemandNow(typeof(TUser), rule, "Create");
        var (name, password, apply) = await read().ConfigureAwait(false);
        return await Created<TUser, TKey>(name, password, apply, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<TUser> Created<TUser, TKey>(
        string name, string password, Action<TUser>? apply, CancellationToken cancellationToken)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        TUser? made = null;
        var result = await Accounts.Create<TUser>(name, password, user =>
        {
            apply?.Invoke(user);
            made = user;
        }, cancellationToken).ConfigureAwait(false);

        Refuse<TUser, TKey>(result);
        return made ?? throw new InvalidOperationException($"Creating the {typeof(TUser).Name} succeeded without one being made.");
    }

    /// <summary>
    /// Changes an account in one transaction, as its request says: the app's own columns — loaded and checked by what the
    /// request was read as, its rule asked — then what it signs in with, then its password unless none is given.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Update</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="id">The user's id.</param>
    /// <param name="request">The request the entry was called with, or null for a user that keeps no version.</param>
    /// <param name="apply">
    /// Writes the request's own columns onto the loaded user, and hands back what it signs in with from now on — the name it
    /// has changes nothing, as null does — and its new password, or null or blank to keep the one it has.
    /// </param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>The user as saved.</returns>
    /// <exception cref="UnprocessableContent">The name is taken or malformed (<c>Name</c>), or the password is refused (<c>Password</c>).</exception>
    /// <exception cref="NotFound">No account of the tenant in flight has that id, or it is an administrator's.</exception>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    /// <exception cref="Stale">Something the request holds was saved by someone else since it was read.</exception>
    public static Task<TUser> Update<TUser, TKey>(
        IAuthorizeData[]? rule,
        TKey id,
        GeneratedRequest<TUser>? request,
        Func<TUser, Task<(string? Name, string? Password)>> apply,
        CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);

        return Db.Transaction(async () =>
        {
            // The own columns first: the version the request was read at is the one the row is at until this save moves it.
            (string? Name, string? Password) signsInWith = (null, null);
            async Task Applied(TUser user) => signsInWith = await apply(user).ConfigureAwait(false);
            await (request is null
                ? GeneratedOperations.Run<TUser>("Update", rule, id, version: null, Applied, cancellationToken)
                : GeneratedOperations.RunRequest<TUser>("Update", rule, manyAggregates: null, forUpdate: null, id, request, Applied, given: null, cancellationToken))
                .ConfigureAwait(false);

            var account = AccountOf<TUser, TKey>(id);
            if (signsInWith.Name is { } name)
            {
                Refuse<TUser, TKey>(await Reached<TUser, AuthResult>(id, () => Accounts.Rename(account, name, cancellationToken)).ConfigureAwait(false));
            }

            Refuse<TUser, TKey>(await Reached<TUser, AuthResult>(id, () => Accounts.SetPassword(account, signsInWith.Password, cancellationToken)).ConfigureAwait(false));

            // The name and the password moved the version on: the form that holds the request knows this save as its own by it.
            var saved = await GeneratedOperations.Stored<TUser>(id, cancellationToken).ConfigureAwait(false);
            request?.NoteSaved(saved);
            return saved;
        }, Together, cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     Deletes an account with its sessions and passkeys, in one transaction. From a page's event the reader is told once
    ///     when somebody changed the account since the page showed it, and the next press deletes it.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Delete</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="id">The user's id.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the account is gone.</returns>
    /// <exception cref="NotFound">No account of the tenant in flight has that id, or it is an administrator's.</exception>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    /// <exception cref="Stale">Something the page shows of the account was changed since.</exception>
    public static Task Delete<TUser, TKey>(IAuthorizeData[]? rule, TKey id, CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        WriteAuthorization.DemandNow(typeof(TUser), rule, "Delete");
        cancellationToken = Ambient.Or(cancellationToken);

        var account = AccountOf<TUser, TKey>(id);
        return ShownDeletes.Run<TUser>(PageVersions.Page, id, given: null, held: null, Removed, cancellationToken);

        // What the user's own Deleting() refuses is said in place of "changed meanwhile", as every entry's delete says it.
        Task Removed(RowVersion? version) => StaleExplanation.Explained(
            version,
            () => Reached<TUser, bool>(id, async () =>
            {
                await Accounts.Remove(account, version, cancellationToken).ConfigureAwait(false);
                return true;
            }),
            () => StaleExplanation.Deletion<TUser>(
                id, fresh => WriteAuthorization.Demand(typeof(TUser), rule, fresh, "Delete", cancellationToken), cancellationToken));
    }

    /// <summary>
    ///     Tries the delete of an account without doing it: whether the caller may reach it, what its own <c>Deleting()</c> and
    ///     the rows that still point at it would refuse, and a stale version — with nothing deleted.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Delete</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="id">The user's id.</param>
    /// <param name="version">The version the caller read, or null for the account as it stands.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <returns>Every failure the delete would be refused for; empty when it would go through.</returns>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    public static async Task<IReadOnlyList<FieldFailure>> TryDelete<TUser, TKey>(
        IAuthorizeData[]? rule, TKey id, RowVersion? version, CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        cancellationToken = Ambient.Or(cancellationToken);
        try
        {
            var account = AccountOf<TUser, TKey>(id);
            await Reached<TUser, bool>(id, async () =>
            {
                await Accounts.Reach(account, cancellationToken).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        catch (NotFound gone)
        {
            // An account that is there but not the caller's to reach is no account to them. One that is gone is said as every
            // aggregate's delete says it, by the try below.
            if (await GeneratedModelWrites.FindUnnoted<TUser>(id, cancellationToken).ConfigureAwait(false) is not null)
            {
                return gone.Failures;
            }
        }

        return await GeneratedOperations.TryRemove<TUser>("Delete", rule, id, version, static user => user.Delete(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     What a request's fields refused already, with what Rask.Auth would refuse of the name beside it — taken, or no name
    ///     — so a form says it as the field is left and not at the save. Asked only for an administrator, as the save is.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="failures">What the request's own members were refused for.</param>
    /// <param name="name">The name as typed, or null for none.</param>
    /// <param name="id">The account being changed, whose own name is not taken; its default for a new one.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Every failure, the name's last.</returns>
    public static async ValueTask<IReadOnlyList<FieldFailure>> Check<TUser, TKey>(
        IReadOnlyList<FieldFailure> failures, string? name, TKey? id, CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(failures);
        if (string.IsNullOrWhiteSpace(name) || failures.Any(static failure => failure.Fields?.Contains(NameField, StringComparer.Ordinal) == true))
        {
            return failures;
        }

        var except = id is null || EqualityComparer<TKey>.Default.Equals(id, default!) ? (Guid?)null : AccountOf<TUser, TKey>(id);
        return await Accounts.NameRefusal(name, except, cancellationToken).ConfigureAwait(false) is { } refused
            ? [.. failures, FailureOf<TUser, TKey>(refused)]
            : failures;
    }

    // The Guid the account is carried as; a text key that holds none is no account's, and answered as a missing row.
    private static Guid AccountOf<TUser, TKey>(TKey id)
        where TKey : notnull =>
        id is string text && !Guid.TryParse(text, out _) ? throw GeneratedOperations.Missing<TUser>(text) : AccountKeys.Of(id);

    // Accounts answers an account it may not reach — none has the id, another tenant's, an administrator's — with one
    // KeyNotFoundException; an entry answers it as every entry answers a missing row.
    private static async Task<T> Reached<TUser, T>(object id, Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (KeyNotFoundException)
        {
            throw GeneratedOperations.Missing<TUser>(id);
        }
    }

    // A refusal under the parameter it is about, as a form shows it under that field.
    private static void Refuse<TUser, TKey>(AuthResult result)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new FieldsRefused([FailureOf<TUser, TKey>(result)]);
    }

    private static FieldFailure FailureOf<TUser, TKey>(AuthResult result)
        where TUser : Aggregate<TKey>, IAccount
        where TKey : notnull =>
        result.Error switch
        {
            AuthError.DuplicateAccount => new FieldFailure(
                AccountName<TUser, TKey>.IsEmail ? AccountSentences.EmailTaken() : AccountSentences.NameTaken(), [NameField]),
            AuthError.InvalidEmail => new FieldFailure(result.Message ?? AccountSentences.EmailInvalid(), [NameField]),
            AuthError.WeakPassword => new FieldFailure(result.Message ?? nameof(AuthError.WeakPassword), [PasswordField]),
            _ => new FieldFailure(result.Message ?? result.Error.ToString(), []),
        };
}
