using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;

namespace Rask.Core.Components;

/// <summary>
///     Headless renderer for <see cref="IToaster" /> messages — the display half of Rask's toasts
///     (a flash-message pattern). Mount <b>one</b> in the app layout (so it persists across client-side
///     navigations): it resolves the scoped <see cref="IToaster" />, subscribes to
///     <see cref="IToaster.Changed" />, and <see cref="IToaster.Consume" />s the queue into its own list.
///     The caller owns the markup via <see cref="Template" /> — Core ships no visual (see
///     <c>Rask.Ui</c>'s <c>Ui.Toast</c> for a ready-made one).
///     <para>
///         Draining moves messages out of the service (consumed-once) and into this outlet, which then
///         owns their on-screen lifetime: the <c>dismiss</c> callback handed to <see cref="Template" />
///         removes a message by <see cref="ToastMessage.Id" /> (wire it to a close button or an
///         auto-hide toast). When no message is showing, the outlet renders nothing. Every message stays
///         until it is dismissed: how many show, and how, is the template's to say.
///     </para>
///     <para>
///         Set <see cref="AutoDismissAfter" /> to have each shown message remove itself after a delay —
///         a one-shot timer per message that calls the same dismiss path — so any <see cref="Template" />
///         (even one whose element has no timer of its own) auto-dismisses without extra wiring.
///     </para>
/// </summary>
public sealed partial class ToastOutlet : Component
{
    // Own gate: the dismiss callback, Changed handler and auto-dismiss timers may run from a
    // timer/thread-pool thread while Render enumerates. Mirrors Toaster's own locking discipline.
    private readonly Lock _gate = new();
    private readonly List<ToastMessage> _messages = [];

    // One-shot auto-dismiss timers, keyed by message id — created on drain when AutoDismissAfter is set,
    // disposed when the message is dismissed (by hand or by the timer itself) or the outlet unmounts.
    private readonly Dictionary<int, Timer> _timers = [];

    // Cached at mount: LiveRenderContext.Current is null during disposal, so Unmount can't re-resolve
    // the service to detach the handler (same reason NavLink caches RouteState).
    private IToaster? _toaster;

    // Cached at mount for the same reason: a navigation (a new Path) forgets the toasts showing unless the outlet
    // keeps them (KeepsAcrossNavigation).
    private RouteState? _route;
    private Navigator? _navigator;
    private string? _path;

    /// <summary>
    ///     Renders the currently-showing messages. Receives a <c>dismiss</c> callback that removes a
    ///     message by <see cref="ToastMessage.Id" />. Invoked only when at least one message is showing.
    /// </summary>
    public required Func<IReadOnlyList<ToastMessage>, Action<int>, Component> Template { get; set; }

    /// <summary>
    ///     When set, each shown message is auto-removed after this delay by a one-shot timer that calls
    ///     the same dismiss path used by the close button. Null (default) keeps every message until it is
    ///     dismissed by hand. A non-positive value is treated as null.
    /// </summary>
    public TimeSpan? AutoDismissAfter { get; set; }

    // Holds mutable, framework-unobserved state (_messages, drained out-of-band on IToaster.Changed), so
    // the render cache must not pin an earlier snapshot. Same rationale as ValidationMessage.
    protected override bool BypassRenderCache => true;

    // The template writes each toast's own countdown for the browser to run (the kit's data-rask-dismiss-after, which
    // pauses under the pointer), so the outlet starts no timer of its own beside it.
    internal bool TemplateTimes { get; set; }

    // The template is asked for its markup with no toast to show as well, so what it draws keeps its place in the
    // page: a toast arriving or leaving is then a change INSIDE an element the live diff can patch. An outlet that
    // renders nothing until there is a toast moves every sibling after it when one arrives, and a change by position
    // is answered with the whole document. The kit's template does this (Ui.Toast), as Flux's <ui-toast> does.
    internal bool TemplateKeepsItsPlace { get; set; }

    // Toasts showing when the page navigates stay, as Flux's do inside `@persist('toast')`. Off, a navigation takes
    // them away, as Flux's `wire:navigate` swaps its <flux:toast> out with the page — and a toast raised by the handler
    // that navigates still shows on the new page, whichever render drew it first: a repaint made while that handler awaits
    // draws it on the page it is about to leave. Only the toasts from before the reader's last event go. A raw
    // outlet keeps them (it mounts once in the layout for that); the kit's Ui.Toast and the host's own forget them
    // unless Ui.Toast.Persist() says otherwise.
    internal bool KeepsAcrossNavigation { get; set; } = true;

    // The one the host mounts for an app that mounts none (see RootErrorBoundary): it steps aside for the app's own.
    internal bool BuiltIn { get; init; }

    private bool StepsAside => BuiltIn && _toaster is Toaster { HasAppOutlet: true };

    protected override Task OnMount()
    {
        _toaster = LiveRenderContext.Current?.Services?.GetService<IToaster>();
        if (_toaster is not null)
        {
            if (!BuiltIn && _toaster is Toaster session)
            {
                session.AppOutletMounted();
            }
            else if (_toaster is Toaster own)
            {
                own.BuiltInHandsOver = HandOver;
            }

            _toaster.Changed += OnToastChanged;
            _route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
            _navigator = LiveRenderContext.Current?.Services?.GetService<Navigator>();
            if (_navigator is not null && _toaster is Toaster raised)
            {
                _navigator.Toasts = raised;
            }

            if (_route is not null)
            {
                _path = _route.Path;
                _route.Changed += OnRouteChanged;
            }

            // Drain anything queued before this outlet mounted — the common case, where a producer set a
            // toast on the previous page and navigated here. Mount runs before the first Render, so the
            // messages appear on first paint without an explicit StateHasChanged.
            Drain();
        }
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        if (_toaster is not null)
        {
            _toaster.Changed -= OnToastChanged;
            if (_route is not null)
            {
                _route.Changed -= OnRouteChanged;
            }

            if (!BuiltIn && _toaster is Toaster session)
            {
                session.AppOutletUnmounted();
            }
            else if (_toaster is Toaster own)
            {
                own.BuiltInHandsOver = null;
            }
        }

        lock (_gate)
        {
            foreach (var timer in _timers.Values)
            {
                timer.Dispose();
            }

            _timers.Clear();
        }
        return Task.CompletedTask;
    }

    protected override Component? Render()
    {
        // Drawn here, on the render the new toast asked for, rather than the moment it was added: by now the code that
        // raised it has run, so its steps — Title, Action, For — are part of it.
        if (StepsAside)
        {
            return null;
        }

        if (_toaster is not null)
        {
            Drain();
        }

        ToastMessage[] snapshot;
        lock (_gate)
        {
            if (_messages.Count == 0)
            {
                return TemplateKeepsItsPlace ? Template([], Dismiss) : null;
            }

            Refresh();
            if (_messages.Count == 0 && !TemplateKeepsItsPlace)
            {
                return null;
            }

            snapshot = [.. _messages];
        }

        return Template(snapshot, Dismiss);
    }

    // A step that landed after this outlet drew the toast (see Toaster.Latest): take the new version, and a new
    // .For/.UntilDismissed() restarts or cancels its timer. Called under _gate.
    private void Refresh()
    {
        if (_toaster is not Toaster session)
        {
            return;
        }

        for (var i = 0; i < _messages.Count; i++)
        {
            var latest = session.Latest(_messages[i]);
            if (ReferenceEquals(latest, _messages[i]))
            {
                continue;
            }

            // Work that has ended is news now, and stays as long as news does.
            if (latest.Duration != _messages[i].Duration || latest.Level != _messages[i].Level)
            {
                if (_timers.Remove(latest.Id, out var old))
                {
                    old.Dispose();
                }

                Schedule(latest);
            }

            _messages[i] = latest;
        }

        foreach (var closed in _messages.Where(static message => message.IsClosed).ToArray())
        {
            Forget(closed.Id);
        }
    }

    private void Schedule(ToastMessage message)
    {
        if (TemplateTimes || message.Level is ToastLevel.Loading)
        {
            return;
        }

        // The toast's own .For(…) or .UntilDismissed(), else the outlet's default.
        if ((message.Duration ?? AutoDismissAfter) is { } d && d > TimeSpan.Zero && d != Timeout.InfiniteTimeSpan)
        {
            var id = message.Id;
            _timers[id] = new Timer(_ => Dismiss(id), null, d, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnToastChanged(object? sender, EventArgs e)
    {
        if (!StepsAside)
        {
            StateHasChanged();
        }
    }

    // A new page: the toasts drawn on the one before go with it, unless the outlet keeps them. A change of query alone
    // (a pager, a filter) is the same page.
    private void OnRouteChanged(object? sender, EventArgs e)
    {
        var path = _route!.Path;
        if (string.Equals(path, _path, StringComparison.Ordinal))
        {
            return;
        }

        _path = path;
        if (StepsAside)
        {
            return;
        }

        lock (_gate)
        {
            // Work of the page that was left is no news on the next one, whatever the outlet keeps.
            var left = _messages.Where(message => (!KeepsAcrossNavigation || message.Level is ToastLevel.Loading) && !StaysOnTheNextPage(message)).ToArray();
            if (left.Length == 0)
            {
                return;
            }

            foreach (var message in left)
            {
                Forget(message.Id);
            }
        }

        StateHasChanged();
    }

    // News of the event that moved the page, not of the page it left. With no navigator nobody says when an event began.
    private bool StaysOnTheNextPage(ToastMessage message) =>
        _navigator is not null && _toaster is Toaster raised && raised.IsOfTheLastEvent(message.Id);

    private void Drain()
    {
        if (StepsAside)
        {
            return;
        }

        ToastMessage[] incoming = [.. _toaster!.Consume().Where(static message => !message.IsClosed)];
        if (incoming.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            _messages.AddRange(incoming);
            foreach (var message in incoming)
            {
                Schedule(message);
            }
        }
    }

    // The app's own outlet has come: what this one shows is that one's now.
    private ToastMessage[] HandOver()
    {
        ToastMessage[] held;
        lock (_gate)
        {
            held = [.. _messages];
            foreach (var message in held)
            {
                Forget(message.Id);
            }
        }

        if (held.Length > 0)
        {
            StateHasChanged();
        }

        return held;
    }

    // Takes one off the list and stops its timer. Called under _gate.
    private void Forget(int id)
    {
        _messages.RemoveAll(m => m.Id == id);
        if (_timers.Remove(id, out var timer))
        {
            timer.Dispose();
        }
    }

    private void Dismiss(int id)
    {
        lock (_gate)
        {
            Forget(id);
        }

        StateHasChanged();
    }
}
