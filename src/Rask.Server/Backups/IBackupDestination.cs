namespace Rask.Backups;

/// <summary>
/// Where backups are kept, off the box: a directory (a mounted disk, a network share) or an Azure Blob container. The box
/// only ever ADDS to it — never overwrites, never deletes what it cannot — so a credential that can do nothing else (an
/// Azure SAS with create permission alone) is all the running app holds. Reading back is a restore's, with a credential
/// given at restore time.
/// </summary>
internal interface IBackupDestination
{
    /// <summary>Where it is, for messages — never a credential.</summary>
    string Describe { get; }

    /// <summary>Whether this destination can delete what is past retention, or leaves that to the storage's own lifecycle.</summary>
    bool Prunes { get; }

    /// <summary>
    /// Adds <paramref name="content"/> as <paramref name="path"/>. One already there is left as it is and counts as added —
    /// a backup sent before whose answer was lost — since nothing may ever be written over.
    /// </summary>
    Task Add(string path, Stream content, CancellationToken cancellationToken);

    /// <summary>Every path under <paramref name="prefix"/>; needs the read credential on a destination that has one.</summary>
    Task<IReadOnlyList<string>> List(string prefix, CancellationToken cancellationToken);

    /// <summary>Copies <paramref name="path"/> into <paramref name="into"/>; needs the read credential on a destination that has one.</summary>
    Task Download(string path, Stream into, CancellationToken cancellationToken);

    /// <summary>Deletes what was taken before <paramref name="cutoff"/> under <paramref name="prefix"/>; how many. Nothing where <see cref="Prunes"/> is false.</summary>
    Task<int> Prune(string prefix, DateTimeOffset cutoff, CancellationToken cancellationToken);
}
