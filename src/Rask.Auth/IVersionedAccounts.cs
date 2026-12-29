using Rask.Values;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>Rask's own <see cref="IAccounts" />, which removes an account only at the version its reader saw.</summary>
internal interface IVersionedAccounts
{
    /// <summary>Removes the account as <see cref="IAccounts.Remove(Guid, CancellationToken)" /> does, refused when it was saved since.</summary>
    /// <param name="id">The account's id.</param>
    /// <param name="version">The version it is removed at; null removes it as it stands.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    Task Remove(Guid id, RowVersion? version, CancellationToken cancellationToken);

    /// <summary>Refuses, as removing it would, a caller who is no administrator and an account they may not reach; changes nothing.</summary>
    /// <param name="id">The account's id.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    Task Reach(Guid id, CancellationToken cancellationToken);

    /// <summary>
    ///     Why the name cannot be this account's, as creating or renaming it would answer; null when it can — and for a caller
    ///     who may not manage accounts, who is told nothing of which names there are.
    /// </summary>
    /// <param name="name">The name as typed.</param>
    /// <param name="except">The account that may hold it already: the one being renamed; null for a new one.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    Task<AuthResult?> NameRefusal(string name, Guid? except, CancellationToken cancellationToken);
}
