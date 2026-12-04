namespace Rask.Values;

/// <summary>Opens a stored file's bytes as they were given: Rask.Storage's half of <c>StoredFile&lt;T&gt;.Open()</c>.</summary>
internal interface IStoredFileOpener
{
    /// <summary>The bytes of <paramref name="id" />, decompressed, or null when there is no such file for this tenant.</summary>
    Task<Stream?> Open(Guid id, CancellationToken cancellationToken);
}
