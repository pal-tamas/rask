namespace Rask.Storage;

/// <summary>Settings for <see cref="StorageProvider.Disk"/>.</summary>
/// <settings section="Rask:Storage:Disk" page="file-providers" says="a folder" />
public sealed class DiskStorageOptions
{
    /// <summary>
    /// The directory files are written under. Unset, it is <c>/data/files</c> when the <c>/data</c> deploy volume
    /// exists, and <c>storage/</c> under the content root otherwise. A relative path is resolved against the
    /// content root.
    /// </summary>
    public string? Root { get; set; }
}
