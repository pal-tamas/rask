using System.ComponentModel;
using Microsoft.AspNetCore.Authorization;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
/// The run of the entries the build generates onto the app's user — <c>await User.Create(name, password, fullName)</c>,
/// <c>await User.Update(id, version, name, password, fullName)</c>, <c>await User.Delete(id)</c> — so an app writes its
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
    /// Creates an account in the tenant in flight, the app's own columns set by <paramref name="apply" />, and hands it back.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Create</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="name">What it signs in with: the address, or the <c>[SignInName]</c> name.</param>
    /// <param name="password">Its password, held only long enough to hash it.</param>
    /// <param name="apply">Sets the app's own columns on the new user, or null when it has none.</param>
    /// <param name="cancellationToken">Cancels the save; unset, the work this call belongs to does.</param>
    /// <returns>The saved user.</returns>
    /// <exception cref="UnprocessableContent">The name is taken or malformed (<c>Name</c>), or the password is refused (<c>Password</c>).</exception>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    public static Task<TUser> Create<TUser, TKey>(
        IAuthorizeData[]? rule,
        string name,
        string password,
        Action<TUser>? apply,
        CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(password);
        WriteAuthorization.DemandNow(typeof(TUser), rule, "Create");
        return Created<TUser, TKey>(name, password, apply, cancellationToken);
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
    /// Changes an account in one transaction: the app's own columns by <paramref name="apply" /> — loaded at
    /// <paramref name="version" />, its rule asked — then what it signs in with, then its password unless that is blank.
    /// </summary>
    /// <typeparam name="TUser">The app's user.</typeparam>
    /// <typeparam name="TKey">Its key.</typeparam>
    /// <param name="rule">What the user's <c>Update</c> asks — its <c>[Authorize]</c> — or null for nothing.</param>
    /// <param name="id">The user's id.</param>
    /// <param name="version">The version the caller read, or null for the user as it now stands.</param>
    /// <param name="name">What it signs in with from now on; the one it has changes nothing.</param>
    /// <param name="password">Its new password, or null or blank to keep the one it has.</param>
    /// <param name="apply">Sets the app's own columns on it, or null when it has none.</param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>The user as saved.</returns>
    /// <exception cref="UnprocessableContent">The name is taken or malformed (<c>Name</c>), or the password is refused (<c>Password</c>).</exception>
    /// <exception cref="NotFound">No account of the tenant in flight has that id, or it is an administrator's.</exception>
    /// <exception cref="Forbidden">The rule, or the administrator <see cref="Accounts" /> asks for, does not admit the signed-in user.</exception>
    public static Task<TUser> Update<TUser, TKey>(
        IAuthorizeData[]? rule,
        TKey id,
        RowVersion? version,
        string name,
        string? password,
        Action<TUser>? apply,
        CancellationToken cancellationToken = default)
        where TUser : Aggregate<TKey>, IAccount, new()
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        cancellationToken = Ambient.Or(cancellationToken);

        return Db.Transaction(async () =>
        {
            // The own columns first: the version the caller read is the one the row is at until this save moves it.
            await GeneratedOperations.Run<TUser>("Update", rule, id, version, user =>
            {
                apply?.Invoke(user);
                return Task.CompletedTask;
            }, cancellationToken).ConfigureAwait(false);

            var account = AccountOf<TUser, TKey>(id);
            Refuse<TUser, TKey>(await Reached<TUser, AuthResult>(id, () => Accounts.Rename(account, name, cancellationToken)).ConfigureAwait(false));
            Refuse<TUser, TKey>(await Reached<TUser, AuthResult>(id, () => Accounts.SetPassword(account, password, cancellationToken)).ConfigureAwait(false));
            return await GeneratedOperations.Stored<TUser>(id, cancellationToken).ConfigureAwait(false);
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
            () => StaleExplanation.Deletion<TUser>(id, cancellationToken));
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

        var failure = result.Error switch
        {
            AuthError.DuplicateAccount => new FieldFailure(
                AccountName<TUser, TKey>.IsEmail ? AccountSentences.EmailTaken() : AccountSentences.NameTaken(), [NameField]),
            AuthError.InvalidEmail => new FieldFailure(result.Message ?? AccountSentences.EmailInvalid(), [NameField]),
            AuthError.WeakPassword => new FieldFailure(result.Message ?? nameof(AuthError.WeakPassword), [PasswordField]),
            _ => new FieldFailure(result.Message ?? result.Error.ToString(), []),
        };

        throw new FieldsRefused([failure]);
    }
}
