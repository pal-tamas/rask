namespace Rask.Core;

public abstract partial class Component
{
    /// <summary>
    ///     Whether the handler <paramref name="id" /> names is the one a render made now would register again.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Asked on the render root between two events of a batch, when the earlier ones have changed the page
    ///         and not rendered it yet. A render re-runs the components that are dirty and, through changed props,
    ///         the ones below them — and a component that runs again makes its handlers again, closing over what
    ///         that render computed. So a handler whose component, and every component above it, is clean is the
    ///         same delegate after the render as before it: running it first changes nothing it can see.
    ///     </para>
    ///     <para>
    ///         Anything else answers <c>false</c> and the host renders first, exactly as it did before events were
    ///         batched: a dirty component on the way up, an id the page does not have (the render may be what
    ///         brings it), or a component the last walk did not reach.
    ///     </para>
    /// </remarks>
    /// <param name="id">The handler id the browser sent.</param>
    /// <param name="parents">The tree as last rendered, child to parent — from <see cref="MapParents" />.</param>
    internal bool HandlerOutlivesRender(string id, Dictionary<Component, Component> parents) =>
        HandlerOutlivesRender(id, default, parents);

    /// <inheritdoc cref="HandlerOutlivesRender(string, Dictionary{Component, Component})" />
    /// <param name="id">The handler id the browser sent.</param>
    /// <param name="sent">
    ///     The event itself, which says which page it was read from: the handler asked about is the one that
    ///     page had under the id, as the page has it now — the one a dispatch would run.
    /// </param>
    /// <param name="parents">The tree as last rendered, child to parent — from <see cref="MapParents" />.</param>
    internal bool HandlerOutlivesRender(string id, System.Text.Json.JsonElement sent, Dictionary<Component, Component> parents)
    {
        if (!TryFindHandler(id, sent, out var entry, asking: true))
        {
            return false;
        }

        var component = entry.Owner;
        while (component._live is not { StateDirty: true } and not { PropsDirty: true })
        {
            if (ReferenceEquals(component, this))
            {
                return true;
            }

            if (!parents.TryGetValue(component, out var parent))
            {
                return false;
            }

            component = parent;
        }

        return false;
    }

    /// <summary>
    ///     Whether <paramref name="component" />, mounted under this render root, is sure to be there after the render
    ///     its batch owes: no component above it is dirty, so no render can take it away.
    /// </summary>
    /// <remarks>
    ///     Asked between two published events of a batch (<c>LiveDeliveries</c>). Only a component above it can take a
    ///     component off the page, so its own dirt does not count. A component the last walk did not reach answers
    ///     <c>false</c>, and the delivery waits for the render.
    /// </remarks>
    /// <param name="component">The component a delivery is for.</param>
    /// <param name="parents">The tree as last rendered, child to parent — from <see cref="MapParents" />.</param>
    internal bool StaysThroughRender(Component component, Dictionary<Component, Component> parents)
    {
        while (!ReferenceEquals(component, this))
        {
            if (!parents.TryGetValue(component, out var parent) || parent._live is { StateDirty: true } or { PropsDirty: true })
            {
                return false;
            }

            component = parent;
        }

        return true;
    }

    /// <summary>
    ///     Fills <paramref name="parents" /> with the tree rendered from this root as its last finished walk left it, child to
    ///     parent. Asked from any thread, a walk under way included.
    /// </summary>
    /// <remarks>
    ///     Only a walk writes the child maps, and it says when it begins and when it has ended, under the same lock. While one
    ///     runs — a handler that awaits is drawn again meanwhile, on another thread — the answer is the map that walk made of
    ///     the tree before it touched it, and between two walks the tree itself, which none can begin to rewrite before this
    ///     returns. Nobody waits for a walk: only for the few microseconds the map takes.
    /// </remarks>
    internal void MapParents(Dictionary<Component, Component> parents)
    {
        // Never walked as a root: nothing rewrites it.
        if (_live?.ParentMap is not { } before)
        {
            MapChildren(parents);
            return;
        }

        lock (before)
        {
            if (!_live.IsWalked)
            {
                MapChildren(parents);
                return;
            }

            foreach (var (child, parent) in before)
            {
                parents.TryAdd(child, parent);
            }
        }
    }

    private void MapChildren(Dictionary<Component, Component> parents)
    {
        if (_live?.Children is null)
        {
            return;
        }

        foreach (var child in _live.Children.Values)
        {
            child.MapUnder(this, parents);
        }
    }

    // An instance met twice keeps the parent it was first met under, and is not walked again.
    private void MapUnder(Component parent, Dictionary<Component, Component> parents)
    {
        if (parents.TryAdd(this, parent))
        {
            MapChildren(parents);
        }
    }
}
