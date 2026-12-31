using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Rask.Core;

public static partial class BuilderRuntime
{
    /// <summary>
    ///     What an attribute step (<c>Data</c>, <c>Aria</c>…) leaves: <paramref name="value" /> itself on the chain's first
    ///     write of this render, what is there and <paramref name="value" /> on every later one, so
    ///     <c>.Aria("label", "Bold").Aria("pressed", "true")</c> says both. The same name again takes the later value.
    /// </summary>
    /// <remarks>
    ///     The first write is told as <see cref="JoinClass" /> tells it, by the prop's pending bit: it replaces what the last
    ///     render left, so a name no longer said is gone.
    /// </remarks>
    /// <param name="target">The component the step writes.</param>
    /// <param name="bit">The prop's pending bit, or 0 for a prop the entry resets eagerly.</param>
    /// <param name="current">The prop's value now.</param>
    /// <param name="value">What the step was given.</param>
    /// <returns>The value to store.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IReadOnlyDictionary<string, string?>? JoinBag(
        Component target, ulong bit, IReadOnlyDictionary<string, string?>? current, IReadOnlyDictionary<string, string?>? value)
    {
        var slots = CollectionsMarshal.AsSpan(_slots);
        for (var i = slots.Length - 1; i >= 0; i--)
        {
            ref var slot = ref slots[i];
            if (ReferenceEquals(slot.Target, target))
            {
                var isFirst = (slot.PendingMask & bit) != 0;
                slot.PendingMask &= ~bit;
                return isFirst ? value : JoinBags(current, value);
            }
        }

        return Live.LiveRenderContext.Walking is null ? JoinBags(current, value) : value;
    }

    private static IReadOnlyDictionary<string, string?>? JoinBags(
        IReadOnlyDictionary<string, string?>? first, IReadOnlyDictionary<string, string?>? second)
    {
        if (second is null or { Count: 0 })
        {
            return first;
        }

        if (first is null or { Count: 0 })
        {
            return second;
        }

        var pairs = new List<(string Name, string? Value)>(first.Count + second.Count);
        foreach (var (name, was) in first)
        {
            pairs.Add((name, second.TryGetValue(name, out var now) ? now : was));
        }

        foreach (var (name, value) in second)
        {
            if (!first.ContainsKey(name))
            {
                pairs.Add((name, value));
            }
        }

        return new AttrBag(CollectionsMarshal.AsSpan(pairs));
    }
}
