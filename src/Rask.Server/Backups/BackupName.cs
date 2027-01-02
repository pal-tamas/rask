using System.Globalization;
using System.Text.RegularExpressions;

namespace Rask.Backups;

/// <summary>
/// The name every backup carries, wherever it is kept: <c>{database}_{kind}_{stamp}[_{label}].{bak|trn|dump}[.gz]</c>, e.g.
/// <c>shop_log_20261203T091500Z.trn.gz</c>. Everything a restore needs to plan is in it — whose it is, what it holds and
/// when it was taken — so planning reads a listing and never opens a file.
/// </summary>
/// <param name="Database">The database it is a backup of.</param>
/// <param name="Kind">What it holds.</param>
/// <param name="Taken">When it was taken, to the second, in UTC.</param>
/// <param name="Label">What it was taken for (<c>pre-deploy</c>), or null for a scheduled one.</param>
/// <param name="Extension">What the provider wrote: <c>bak</c> or <c>trn</c> on SQL Server, <c>dump</c> on PostgreSQL.</param>
/// <param name="Gzipped">Whether Rask compressed it (the server could not: SQL Server Express has no backup compression).</param>
internal sealed partial record BackupName(
    string Database, BackupKind Kind, DateTimeOffset Taken, string? Label, string Extension, bool Gzipped)
{
    private const string StampFormat = "yyyyMMdd'T'HHmmss'Z'";

    /// <summary>The file name.</summary>
    public string File =>
        $"{Database}_{Kind.ToString().ToLowerInvariant()}_{Taken.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture)}"
        + (Label is null ? "" : "_" + Label)
        + "." + Extension + (Gzipped ? ".gz" : "");

    /// <summary>The file name as the server writes it, before Rask compresses it.</summary>
    public string ServerFile => Gzipped ? File[..^3] : File;

    /// <summary>
    /// Where it is kept at the destination: <c>{database}/{yyyy}/{MM}/{file}</c> — a month a folder, so a listing of one
    /// database never pages through another's, and a storage lifecycle rule can be read by eye.
    /// </summary>
    public string Path =>
        $"{Database}/{Taken.UtcDateTime.ToString("yyyy", CultureInfo.InvariantCulture)}/{Taken.UtcDateTime.ToString("MM", CultureInfo.InvariantCulture)}/{File}";

    /// <summary>A moment as every backup message says it: <c>2026-12-03 09:15:00Z</c>, in UTC like the names.</summary>
    public static string Say(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>A backup of <paramref name="database"/> taken now; the second is the finest grain a name keeps.</summary>
    public static BackupName At(string database, BackupKind kind, DateTimeOffset now, string? label, string extension, bool gzipped)
    {
        if (label is not null && !LabelPattern().IsMatch(label))
        {
            throw new ArgumentException($"'{label}' is no backup label: lower-case letters, digits and '-' only.", nameof(label));
        }

        var second = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
        return new BackupName(database, kind, second, label, extension, gzipped);
    }

    /// <summary>The backup a file name (or a destination path ending in one) names, or null when it names none of Rask's.</summary>
    public static BackupName? Parse(string pathOrFile)
    {
        ArgumentNullException.ThrowIfNull(pathOrFile);
        var file = pathOrFile[(pathOrFile.LastIndexOf('/') + 1)..];
        var match = NamePattern().Match(file);
        if (!match.Success
            || !DateTimeOffset.TryParseExact(match.Groups["stamp"].Value, StampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var taken))
        {
            return null;
        }

        var kind = match.Groups["kind"].Value switch
        {
            "full" => BackupKind.Full,
            "log" => BackupKind.Log,
            _ => BackupKind.Copy,
        };
        var label = match.Groups["label"].Success ? match.Groups["label"].Value : null;
        return new BackupName(match.Groups["db"].Value, kind, taken, label, match.Groups["ext"].Value, match.Groups["gz"].Success);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LabelPattern();

    [GeneratedRegex(
        @"^(?<db>[A-Za-z0-9_]+?)_(?<kind>full|log|copy)_(?<stamp>\d{8}T\d{6}Z)(?:_(?<label>[a-z0-9][a-z0-9-]*))?\.(?<ext>bak|trn|dump)(?<gz>\.gz)?$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamePattern();
}
