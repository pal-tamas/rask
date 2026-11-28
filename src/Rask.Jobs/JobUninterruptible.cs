namespace Rask.Background;

/// <summary>
///     Whether the row being written is work a deploy must not cut (<c>.Uninterruptible()</c>), handed to it for as long as
///     that write is made — ambient, as <see cref="JobNotice" /> hands its title, so every <see cref="IJobs" /> (the real
///     queue and the test fake alike) records it without a parameter of its own.
/// </summary>
internal static class JobUninterruptible
{
    private static readonly AsyncLocal<bool> Current = new();

    /// <summary>Whether the row being written now is uninterruptible.</summary>
    public static bool Pending => Current.Value;

    /// <summary>Marks the rows written until disposed uninterruptible — or not, for <see langword="false" />.</summary>
    public static Scope Use(bool uninterruptible)
    {
        var previous = Current.Value;
        Current.Value = uninterruptible;
        return new Scope(previous);
    }

    /// <summary>Puts the previous mark back.</summary>
    internal readonly struct Scope(bool previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
