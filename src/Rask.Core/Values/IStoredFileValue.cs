namespace Rask.Values;

/// <summary>
///     A <see cref="StoredFile{TSelf}" /> as Rask.Storage handles it, whatever its type: what to store, what it is called
///     once stored, and what its type says of how it is kept.
/// </summary>
internal interface IStoredFileValue
{
    /// <summary>The stored file's id; <see cref="Guid.Empty" /> while pending.</summary>
    Guid Id { get; }

    /// <summary>The bytes still to store, or null once stored.</summary>
    Upload? Pending { get; }

    /// <summary>The form field it was picked in, or null.</summary>
    string? Field { get; }

    /// <summary>What its type says of how it is kept.</summary>
    StoredFileTraits Traits { get; }

    /// <summary>Names the file the store kept, in place.</summary>
    void Stored(Guid id, string name, string contentType, long size, string sha256);
}
