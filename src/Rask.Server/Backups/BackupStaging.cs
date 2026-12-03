using System.IO.Compression;

namespace Rask.Backups;

/// <summary>
/// The directory a backup waits in between the server writing it and the destination holding it — mounted into both the
/// database server's container and the app's, at <paramref name="local"/> here and <paramref name="server"/> there. Anything
/// in it that is a backup's name is a backup not sent yet: the queue is the directory, so one that failed to go is sent by
/// the next run, of any kind, and a log backup missing from the destination never silently breaks the chain after it.
/// </summary>
internal sealed class BackupStaging(string local, string server)
{
    /// <summary>Where the app reads and writes the directory.</summary>
    public string Directory => local;

    /// <summary><paramref name="file"/>'s path as the app sees it.</summary>
    public string Local(string file) => Path.Combine(local, Path.GetFileName(file));

    /// <summary><paramref name="file"/>'s path as the database server sees it (a file name, or a path here).</summary>
    public string ForServer(string file)
    {
        var name = Path.GetFileName(file);
        var separator = server.Contains('\\', StringComparison.Ordinal) && !server.Contains('/', StringComparison.Ordinal) ? "\\" : "/";
        return server.TrimEnd('/', '\\') + separator + name;
    }

    /// <summary>The backups waiting to be sent, oldest first.</summary>
    public IReadOnlyList<BackupName> Waiting(string database)
    {
        if (!System.IO.Directory.Exists(local))
        {
            return [];
        }

        return [.. System.IO.Directory.EnumerateFiles(local)
            .Select(BackupName.Parse)
            .OfType<BackupName>()
            .Where(name => string.Equals(name.Database, database, StringComparison.Ordinal) && File.Exists(Local(name.File)))
            .OrderBy(static name => name.Taken)];
    }

    /// <summary>Compresses the server's <paramref name="serverFile"/> into its <c>.gz</c> beside it, then deletes it.</summary>
    public async Task Gzip(string serverFile, CancellationToken cancellationToken)
    {
        var from = Local(serverFile);
        var part = from + ".gz.part";
        var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        await using (source.ConfigureAwait(false))
        {
            var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            await using (target.ConfigureAwait(false))
            {
                var gzip = new GZipStream(target, CompressionLevel.Optimal);
                await using (gzip.ConfigureAwait(false))
                {
                    await source.CopyToAsync(gzip, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        File.Move(part, from + ".gz", overwrite: true);
        File.Delete(from);
    }

    /// <summary>
    /// Writes <paramref name="content"/> — a backup as the destination keeps it — here as the server's file: gunzipped
    /// when <paramref name="name"/> is gzipped. Answers the local path.
    /// </summary>
    public async Task<string> Receive(BackupName name, Func<Stream, Task> content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(content);
        System.IO.Directory.CreateDirectory(local);
        var path = Local(name.ServerFile);

        // The download's own names, never a backup's: a restore's files must never be taken for ones waiting to be sent.
        var download = path + ".download";
        var restore = path + ".restore";
        var file = new FileStream(download, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            await content(file).ConfigureAwait(false);
        }

        if (!name.Gzipped)
        {
            File.Move(download, restore, overwrite: true);
            return restore;
        }

        var packed = new FileStream(download, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        await using (packed.ConfigureAwait(false))
        {
            var gunzip = new GZipStream(packed, CompressionMode.Decompress);
            await using (gunzip.ConfigureAwait(false))
            {
                var target = new FileStream(restore, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
                await using (target.ConfigureAwait(false))
                {
                    await gunzip.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        File.Delete(download);
        return restore;
    }

    /// <summary>Deletes <paramref name="file"/> here, if it is there.</summary>
    public void Delete(string file)
    {
        var path = Path.IsPathRooted(file) ? file : Local(file);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
