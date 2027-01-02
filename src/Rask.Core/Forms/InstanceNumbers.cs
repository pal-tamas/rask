namespace Rask.Core.Forms;

/// <summary>Numbers the instances of controls and popups nothing names, for the ids they announce themselves by.</summary>
/// <remarks>
///     Outside any generic type on purpose: a static counter inside a generic control is one counter per
///     closed type, so a select of strings and a select of numbers on one page would both be number 1 and collide.
/// </remarks>
internal static class InstanceNumbers
{
    private static int _last;

    /// <summary>The next number, unique in the process.</summary>
    internal static int Next() => Interlocked.Increment(ref _last);
}
