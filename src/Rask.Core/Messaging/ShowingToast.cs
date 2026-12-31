using Rask.Core.Forms;
using Rask.Core.Routing;

namespace Rask.Core.Messaging;

/// <summary>
///     A toast just raised — <c>Toast.Success("Saved")</c> — and the steps that finish it before it is drawn:
///     <c>.Heading("Order 42")</c>, <c>.Action("Undo", …)</c>, <c>.Link("View order", url)</c>, <c>.For(30.Seconds)</c>,
///     <c>.UntilDismissed()</c>.
/// </summary>
public readonly struct ShowingToast
{
    private readonly IToastQueue? _queue;
    private readonly int _id;

    internal ShowingToast(IToastQueue queue, int id)
    {
        _queue = queue;
        _id = id;
    }

    /// <summary>A heading above the message, which then reads as the detail under it.</summary>
    /// <param name="heading">The heading.</param>
    public ShowingToast Heading(string heading) => Change(m => m with { Title = heading });

    /// <summary>A button on the toast; pressing it runs <paramref name="run" /> and dismisses the toast.</summary>
    /// <param name="label">The button's text — <c>"Undo"</c>.</param>
    /// <param name="run">What pressing it does.</param>
    public ShowingToast Action(string label, Action run) => WithAction(label, new Callback(run), run);

    /// <summary>A button on the toast; pressing it awaits <paramref name="run" /> and dismisses the toast.</summary>
    /// <param name="label">The button's text — <c>"Undo"</c>.</param>
    /// <param name="run">What pressing it does — <c>() =&gt; Order.Delete(id)</c>.</param>
    public ShowingToast Action(string label, Func<Task> run) => WithAction(label, new Callback(run), run);

    /// <summary>A link in the action's place, for somewhere to go rather than something to run.</summary>
    /// <param name="label">The link's text — <c>"View"</c>.</param>
    /// <param name="href">Where it goes — <c>Routes.InvoicePage(invoice.Id)</c>.</param>
    public ShowingToast Action(string label, RouteUrl href)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return Change(m => m with { Action = new ToastAction(label, default) { Href = href } });
    }

    // Pressed, it runs in the toasts' outlet, whose drawing is not the page's: the component that wrote the handler is drawn again as after an
    // OnClick of its own. That is the one the handler holds, else the one whose handler said the toast. A page the reader has left is not drawn,
    // and what the button does goes on: "Undo" is pressed from the next page as well.
    private ShowingToast WithAction(string label, Callback run, Delegate written)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        var page = DelegateOwner.Resolve(written) ?? DispatchServicesScope.Dispatching?.Owner;
        return Change(m => m with { Action = new ToastAction(label, page is null ? run : new Callback(Redrawing)) });

        async Task Redrawing()
        {
            page.MarkDirtyForAsyncHandler();
            try
            {
                await run.Invoke();
            }
            finally
            {
                page.StateHasChanged();
            }
        }
    }

    /// <summary>A link under the message — the next step, spelled out.</summary>
    /// <param name="label">The link's text — <c>"View invoice"</c>.</param>
    /// <param name="href">Where it goes — <c>Routes.InvoicePage(invoice.Id)</c>.</param>
    public ShowingToast Link(string label, RouteUrl href)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return Change(m => m with { Link = new ToastLink(label, href) });
    }

    /// <summary>
    ///     How long this one shows, instead of the app's default: <c>.For(30.Seconds)</c>. Zero keeps it until it is
    ///     dismissed.
    /// </summary>
    /// <param name="duration">How long; zero for until dismissed.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration" /> is negative.</exception>
    public ShowingToast For(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        return Change(m => m with { Duration = duration == TimeSpan.Zero ? Timeout.InfiniteTimeSpan : duration });
    }

    /// <summary>Shows until the person dismisses it.</summary>
    public ShowingToast UntilDismissed() => Change(static m => m with { Duration = Timeout.InfiniteTimeSpan });

    /// <summary>Takes it away again, if it is still shown.</summary>
    public void Close() => Change(static m => m with { IsClosed = true });

    // Work it stood for has ended, and it says how.
    internal void Ends(ToastLevel level, string message) => Change(m => m with { Level = level, Message = message });

    private ShowingToast Change(Func<ToastMessage, ToastMessage> change)
    {
        _queue?.Change(_id, change);
        return this;
    }
}
