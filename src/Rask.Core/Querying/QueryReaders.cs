
using Rask.Core.Live;

namespace Rask.Core.Querying;

/// <summary>
///     The components that read a piece of query state during a render, and are therefore owed a
///     re-render when it changes.
/// </summary>
/// <remarks>
///     <para>
///         Shared by <see cref="Query{TResult}" /> and the command types, which need exactly the same
///         thing: notice who is looking, tell them when it moves.
///     </para>
///     <para>
///         A render registers its component while a stream or a fetch, on another thread, may be telling them
///         all: the readers are an array replaced whole under a lock, so a change walks the ones that were
///         there and never a list half-way through an add.
///     </para>
/// </remarks>
internal sealed class QueryReaders
{
    private readonly Lock _gate = new();
    private Reader[] _readers = [];

    /// <summary>
    ///     Registers the component currently rendering, if one is.
    /// </summary>
    /// <remarks>
    ///     The reader stays in the render cache: it renders again when <see cref="RenderAll" /> tells it the
    ///     state moved, and a walk some other component asked for serves its cached output.
    /// </remarks>
    public void Observe()
    {
        if (Reading(out var pass) is { } reader)
        {
            reader.LastReadIn = pass;
        }
    }

    /// <summary>
    ///     The component currently rendering as a reader, registered, for a read that may change the state before it is
    ///     drawn: it has read it once <see cref="Reader.LastReadIn" /> says so. Null outside a render.
    /// </summary>
    /// <param name="pass">The render pass it reads in.</param>
    public Reader? Reading(out long pass)
    {
        if (LiveRenderContext.RenderOwner(out pass) is not { } component)
        {
            return null;
        }

        if (Find(Volatile.Read(ref _readers), component) is { } known)
        {
            return known;
        }

        lock (_gate)
        {
            if (Find(_readers, component) is { } added)
            {
                return added;
            }

            // Weak, so a component that leaves the tree without this being disposed — because it lives in
            // a longer-lived field — cannot be held alive by the cache.
            var reader = new Reader(new WeakReference<Component>(component));
            Volatile.Write(ref _readers, [.. _readers, reader]);
            return reader;
        }
    }

    /// <summary>Re-renders every live reader, dropping any that has been collected.</summary>
    /// <remarks>
    ///     All but the component rendering now when it has not read this yet in that render, and those the same walk has
    ///     yet to come to because they are owed a render already: each will read the state as it stands, and asking for
    ///     another render would only buy a second, identical frame. One that already read it is told like any other — it
    ///     is showing what this held before the change.
    /// </remarks>
    /// <param name="saved">Whether a save changed it: from outside the page, unless the page's own hook made it.</param>
    public void RenderAll(bool saved = false)
    {
        var rendering = LiveRenderContext.RenderOwner(out var pass);
        var collected = false;
        var readers = Volatile.Read(ref _readers);
        if (rendering is null)
        {
            // Every reader first: the first one asked may be drawn before this returns, and the walk that draws it is to
            // draw the others with it, not leave each a render of its own.
            MarkAll();
        }

        foreach (var reader in readers)
        {
            if (!reader.Component.TryGetTarget(out var component))
            {
                collected = true;
            }
            else if (rendering is null)
            {
                if (component.OwesItsRender)
                {
                    component.RenderIsOwedBecause(saved);
                }
            }
            else if (Shows(reader, component, rendering, pass))
            {
                component.StateHasChangedBecause(saved);
            }
        }

        if (collected)
        {
            DropCollected();
        }
    }

    /// <summary>Has every live reader drawn by the page's next render, and asks for none.</summary>
    public void MarkAll()
    {
        foreach (var reader in Volatile.Read(ref _readers))
        {
            if (reader.Component.TryGetTarget(out var component))
            {
                component.MarkDirtyForFrame();
            }
        }
    }

    // Told inside a walk: whether the reader is left showing what was there before once the walk is over.
    private static bool Shows(Reader reader, Component component, Component rendering, long pass) =>
        ReferenceEquals(component, rendering) ? reader.LastReadIn == pass : !component.OwesItsRender;

    public void Clear()
    {
        lock (_gate)
        {
            Volatile.Write(ref _readers, []);
        }
    }

    private void DropCollected()
    {
        lock (_gate)
        {
            Volatile.Write(ref _readers, Array.FindAll(_readers, static reader => reader.Component.TryGetTarget(out _)));
        }
    }

    private static Reader? Find(Reader[] readers, Component component)
    {
        foreach (var reader in readers)
        {
            if (reader.Component.TryGetTarget(out var target) && ReferenceEquals(target, component))
            {
                return reader;
            }
        }

        return null;
    }

    /// <summary>One reading component, and the render pass it last read this in.</summary>
    internal sealed class Reader(WeakReference<Component> component)
    {
        public WeakReference<Component> Component { get; } = component;

        public long LastReadIn { get; set; }
    }
}
