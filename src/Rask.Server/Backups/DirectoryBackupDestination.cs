namespace Rask.Backups;

/// <summary>
/// Backups kept as files under a directory — a disk mounted from elsewhere, a network share. Each is written beside its
/// final name and moved into place, so a half-written file never wears a backup's name; one already there is kept.
/// </summary>
internal sealed class DirectoryBackupDestination(string root) : IBackupDestination
{
    public string Describe => root;

    public bool Prunes => true;

    public async Task Add(string path, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var target = Resolve(path);
        if (File.Exists(target))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var part = target + ".part";
        var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            await file.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            File.Move(part, target, overwrite: false);
        }
        catch (IOException) when (File.Exists(target))
        {
            // Another instance added it first: the one there stays, as nothing is written over.
            File.Delete(part);
        }
    }

    public Task<IReadOnlyList<string>> List(string prefix, CancellationToken cancellationToken)
    {
        var start = Resolve(prefix);
        IReadOnlyList<string> found = !Directory.Exists(start)
            ? []
            : Directory.EnumerateFiles(start, "*", SearchOption.AllDirectories)
                .Where(static file => !file.EndsWith(".part", StringComparison.Ordinal))
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
                .ToList();
        return Task.FromResult(found);
    }

    public async Task Download(string path, Stream into, CancellationToken cancellationToken)
    {
        var file = new FileStream(Resolve(path), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            await file.CopyToAsync(into, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<int> Prune(string prefix, DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var pruned = 0;
        foreach (var path in await List(prefix, cancellationToken).ConfigureAwait(false))
        {
            if (BackupName.Parse(path) is { } name && name.Taken < cutoff)
            {
                File.Delete(Resolve(path));
                pruned++;
            }
        }

        return pruned;
    }

    // Every path is one this code made (BackupName.Path), but it is held under the root all the same.
    private string Resolve(string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path));
        var rootFull = Path.GetFullPath(root);
        if (!full.StartsWith(rootFull, StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{path}' is outside the backup directory.", nameof(path));
        }

        return full;
    }
}
