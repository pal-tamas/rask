using System.Globalization;
using System.Text.RegularExpressions;

namespace Rask.Backups;

/// <summary>
/// The names of the throwaway databases backups make beside the app's — <c>{database}_{purpose}_{stamp}</c> — and the guard
/// every drop and every rehearsal goes through: a name that is not one of these is refused, so no step can ever name the
/// app's own database.
/// </summary>
internal static partial class CopyNames
{
    /// <summary>What a copy is for.</summary>
    internal static readonly string[] Purposes = ["rehearsal", "verify", "restore", "before"];

    /// <summary>A new copy's name for <paramref name="purpose"/>, unique to the second.</summary>
    public static string For(string database, string purpose, DateTimeOffset now)
    {
        if (!Purposes.Contains(purpose, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Not a copy's purpose.");
        }

        return $"{database}_{purpose}_{now.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}";
    }

    /// <summary>Whether <paramref name="name"/> is a copy of <paramref name="database"/> this code made.</summary>
    public static bool IsCopyOf(string database, string name) =>
        name.Length > database.Length + 1
        && name.StartsWith(database + "_", StringComparison.Ordinal)
        && Shape().IsMatch(name[(database.Length + 1)..]);

    /// <summary>Throws unless <paramref name="name"/> is a copy of <paramref name="database"/> (<see cref="IsCopyOf"/>).</summary>
    public static void Ensure(string database, string name)
    {
        if (!IsCopyOf(database, name))
        {
            throw new InvalidOperationException(
                $"'{name}' is not a copy of {database} this app made ({database}_<{string.Join('|', Purposes)}>_<yyyyMMddHHmmss>): refused.");
        }
    }

    /// <summary>Whether <paramref name="name"/> can be written into SQL inside brackets or quotes as it is.</summary>
    public static bool IsPlain(string name) => Plain().IsMatch(name);

    /// <summary>Whether <paramref name="host"/> is a plain host name (a container on the box's network): one token a shell takes as it is.</summary>
    public static bool IsPlainHost(string host) => PlainHost().IsMatch(host);

    [GeneratedRegex("^(?:rehearsal|verify|restore|before)_[0-9]{14}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,99}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Plain();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,99}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainHost();
}
