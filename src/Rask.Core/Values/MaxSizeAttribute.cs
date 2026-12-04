namespace Rask.Values;

/// <summary>
///     The most a stored file type may hold — <c>[MaxSize(Megabytes = 20)]</c> — checked in the browser before the upload
///     and on the server as the value is made. The units add up: <c>[MaxSize(Megabytes = 1, Kilobytes = 512)]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class MaxSizeAttribute : Attribute
{
    private const long Kilobyte = 1024;

    /// <summary>Megabytes (1024 × 1024 bytes).</summary>
    public int Megabytes { get; set; }

    /// <summary>Kilobytes (1024 bytes).</summary>
    public int Kilobytes { get; set; }

    /// <summary>Bytes.</summary>
    public long Bytes { get; set; }

    /// <summary>Every unit together, in bytes.</summary>
    internal long Total => (Megabytes * Kilobyte * Kilobyte) + (Kilobytes * Kilobyte) + Bytes;
}
