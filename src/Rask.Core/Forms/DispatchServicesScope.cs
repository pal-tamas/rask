using Rask.Core.Live;

namespace Rask.Core.Forms;

internal static class DispatchServicesScope
{
    private static readonly AsyncLocal<Frame?> _current = new();

    public static IServiceProvider? Current => _current.Value?.Services;

    /// <summary>
    ///     The handler dispatch in progress in this flow while it runs — the browser raised it — or null: outside every one,
    ///     in a live-event handler (which has no owner), and in work the handler started and did not await, once it ended.
    /// </summary>
    internal static Frame? Dispatching => _current.Value is { Owner: not null, Open: true } frame ? frame : null;

    public static IDisposable Push(IServiceProvider? services) => Push(services, owner: null, root: null);

    /// <summary>
    ///     Pushes the services of a handler <paramref name="owner" /> registered, under the page rooted at
    ///     <paramref name="root" />: the one frame per dispatch carries both, so the page's versions cost no allocation more.
    ///     <paramref name="then" /> is what the page showed as it asked the question the handler answers, when it answers one.
    /// </summary>
    internal static Frame Push(IServiceProvider? services, Component? owner, Component? root, ShownThen? then = null)
    {
        if (owner is not null)
        {
            PageReads.Register();
        }

        var frame = new Frame(_current.Value, services, owner, root, then);
        _current.Value = frame;
        return frame;
    }

    /// <summary>One dispatch: its services, the component whose handler runs, and the loads it made by hand.</summary>
    internal sealed class Frame : IDisposable
    {
        private readonly Frame? _previous;

        // Loads the handler made by hand, noted for the page once it ends: entries it calls meanwhile check what was shown.
        private List<(Component Owner, ShownNote Note)>? _staged;

        internal Frame(Frame? previous, IServiceProvider? services, Component? owner, Component? root, ShownThen? then)
        {
            _previous = previous;
            Services = services;
            Owner = owner;
            Root = root;
            Then = then;
        }

        internal IServiceProvider? Services { get; }

        internal Component? Owner { get; }

        internal Component? Root { get; }

        internal ShownThen? Then { get; }

        internal bool Open { get; private set; } = true;

        internal void Stage(ShownNote note)
        {
            var staged = Volatile.Read(ref _staged) ?? Interlocked.CompareExchange(ref _staged, new List<(Component Owner, ShownNote Note)>(), null) ?? _staged;
            lock (staged)
            {
                staged.Add((Owner!, note));
            }
        }

        public void Dispose()
        {
            Open = false;
            _current.Value = _previous;
            if (Interlocked.Exchange(ref _staged, null) is not { } staged)
            {
                return;
            }

            (Component Owner, ShownNote Note)[] made;
            lock (staged)
            {
                made = [.. staged];
            }

            foreach (var (owner, note) in made)
            {
                ShownVersions.Note(owner, note);
            }
        }
    }
}
