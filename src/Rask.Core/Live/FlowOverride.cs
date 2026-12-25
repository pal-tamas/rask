namespace Rask.Core.Live;

/// <summary>
///     A value one async flow — a test, and what it awaits or starts — holds instead of the process's, until the scope
///     <see cref="Use" /> handed back is disposed. While no flow holds one, asking costs one integer read.
/// </summary>
/// <typeparam name="T">The value.</typeparam>
internal sealed class FlowOverride<T>
{
    private readonly AsyncLocal<Held?> _held = new();
    private int _open;

    /// <summary>The calling flow's own value, when it holds one.</summary>
    internal bool TryGet(out T value)
    {
        if (Volatile.Read(ref _open) != 0 && _held.Value is { } held)
        {
            value = held.Value;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>Whether any flow holds a value now.</summary>
    internal bool AnyOpen => Volatile.Read(ref _open) != 0;

    /// <summary>Makes <paramref name="value" /> the calling flow's until the scope is disposed.</summary>
    /// <remarks>Not async, so it binds the flow of whatever calls it: a test method, or a test class's constructor.</remarks>
    internal IDisposable Use(T value)
    {
        var previous = _held.Value;
        _held.Value = new Held(value);
        Interlocked.Increment(ref _open);
        return new Scope(this, previous);
    }

    private sealed record Held(T Value);

    private sealed class Scope(FlowOverride<T> owner, Held? previous) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner._held.Value = previous;
                Interlocked.Decrement(ref owner._open);
            }
        }
    }
}
