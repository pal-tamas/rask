using System.Text.Json;

namespace Rask.Backups;

/// <summary>
/// When the schedule last took each kind of backup, kept in the staging directory beside the backups — the one place every
/// instance of the app sees (both colours of a blue-green deploy mount it), so a deploy neither restarts the schedule nor
/// doubles it. And the lock that lets one instance at a time back up or restore.
/// </summary>
internal sealed class BackupState
{
    public DateTimeOffset? Full { get; set; }

    public DateTimeOffset? Log { get; set; }

    public DateTimeOffset? Verified { get; set; }

    /// <summary>The state of <paramref name="database"/>'s schedule in <paramref name="staging"/>; a fresh one when none is kept, or it cannot be read.</summary>
    public static BackupState Read(BackupStaging staging, string database)
    {
        var path = PathOf(staging, database);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), BackupStateJson.Default.BackupState) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // A torn or unreadable file costs one whole backup sooner than due, never a skipped one.
            return new();
        }
    }

    /// <summary>Keeps this state, written beside its final name and moved over it.</summary>
    public void Write(BackupStaging staging, string database)
    {
        var path = PathOf(staging, database);
        Directory.CreateDirectory(staging.Directory);
        File.WriteAllText(path + ".part", JsonSerializer.Serialize(this, BackupStateJson.Default.BackupState));
        File.Move(path + ".part", path, overwrite: true);
    }

    /// <summary>
    /// Holds <paramref name="database"/>'s backup lock until disposed, waiting while another instance holds it. An
    /// exclusive open of a file on the shared directory: an advisory lock every instance on the box honours.
    /// </summary>
    public static async Task<IDisposable> Lock(BackupStaging staging, string database, TimeProvider clock, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(staging.Directory);
        var path = Path.Combine(staging.Directory, $".rask-backups-{database}.lock");
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), clock, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string PathOf(BackupStaging staging, string database) =>
        Path.Combine(staging.Directory, $".rask-backups-{database}.json");
}
