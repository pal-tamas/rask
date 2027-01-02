namespace Rask.Core.Live;

/// <summary>
///     The keyed item a handler was rendered for: the key of the nearest keyed element, fragment or provider around
///     it, and what the keys around that one were. Default when nothing around the handler is keyed.
/// </summary>
/// <remarks>
///     A press acts only on the item it was pressed on. An event from an older page is matched to a handler of the
///     page as it is only when both were rendered for the same item, so a press on one row's button never runs
///     another row's, whatever their closures captured (Component.StaleEvents.cs).
/// </remarks>
internal readonly struct HandlerItem
{
    private readonly object? _key;
    private readonly int _outer;

    private HandlerItem(object key, int outer)
    {
        _key = key;
        _outer = outer;
    }

    /// <summary>The item inside this one that <paramref name="key" /> names.</summary>
    internal HandlerItem Inside(object key) =>
        new(key, _key is null ? _outer : HashCode.Combine(_outer, _key.GetHashCode()));

    /// <summary>Whether a handler was rendered for any keyed item at all.</summary>
    internal bool IsKeyed => _key is not null;

    /// <summary>The same item: equal keys, inside equal keys.</summary>
    internal bool Same(HandlerItem other) => _outer == other._outer && Equals(_key, other._key);
}
