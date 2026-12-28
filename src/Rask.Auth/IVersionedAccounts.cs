using Rask.Values;

namespace Rask.Auth;

/// <summary>Rask's own <see cref="IAccounts" />, which removes an account only at the version its reader saw.</summary>
internal interface IVersionedAccounts
{
    /// <summary>Removes the account as <see cref="IAccounts.Remove(Guid, CancellationToken)" /> does, refused when it was saved since.</summary>
    /// <param name="id">The account's id.</param>
    /// <param name="version">The version it is removed at; null removes it as it stands.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    Task Remove(Guid id, RowVersion? version, CancellationToken cancellationToken);
}
