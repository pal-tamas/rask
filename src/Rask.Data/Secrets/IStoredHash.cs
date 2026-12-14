using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     A value kept only as its hash — Rask.Auth's <c>SecretToken</c> — as the data step <see cref="Secrets.Hash{TEntity, TToken}" />
///     reads it: how a plain text becomes the stored hash, and how a stored hash is told from a plain text. Implemented by
///     the hashed value; not an API to write against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStoredHash
{
    /// <summary>The text a column holds in place of <paramref name="plain" />.</summary>
    /// <param name="plain">The value as it was kept before it was hashed.</param>
    /// <returns>Its stored hash.</returns>
    static abstract string HashOf(string plain);

    /// <summary>Whether <paramref name="stored" /> already has the shape of a stored hash.</summary>
    /// <param name="stored">What the column holds.</param>
    /// <returns><see langword="true" /> for a hash, left as it is.</returns>
    static abstract bool IsStoredHash(string stored);
}
