using Rask.Core.Messaging;

namespace Rask;

/// <summary>One toast of the app's, in the parts shadcn draws it with: what <c>Toast.Show</c> said, and what its presses do.</summary>
internal sealed partial class ToastDrawing(ToastMessage said, int index, Action<int> dismiss, TimeSpan timeout)
{
    private bool ShowsToastTitle => said.Title is { Length: > 0 };

    private bool ShowsToastDescription => said.Message.Length > 0 || said.Link is not null;

    private bool ShowsToastAction => said.Action is not null;

    // What can't wait is read out at once, by the words beside the toasts (UiToaster), and the toast itself only once the reader is on it.
    private bool IsUrgent => said.Level is ToastLevel.Error;

    private string Part(string name) => string.Create(CultureInfo.InvariantCulture, $"ui-toast-{said.Id}-{name}");

    private UiToast Toast(UiToast toast) => toast.Key(said.Id).Role(IsUrgent ? "alertdialog" : "dialog").TabIndex(0)
        // Its place until the browser has measured them all.
        .Style(string.Create(CultureInfo.InvariantCulture, $"--toast-index:{index};--toast-offset-y:0px;--toast-swipe-movement-x:0px;--toast-swipe-movement-y:0px"))
        .Aria(Pairs.Of(("modal", "false"), Pairs.When(ShowsToastTitle, "labelledby", Part("title")), Pairs.When(ShowsToastDescription, "describedby", Part("description")),
            Pairs.When(IsUrgent, "hidden", "true")))
        .Data(Pairs.Of(Pairs.When(Shown > TimeSpan.Zero, "rask-dismiss-after", ((long)Shown.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)), ("rask-dismiss-hold", "pointer")));

    // Work still going on stays until it has ended.
    private TimeSpan Shown => said.Level is ToastLevel.Loading ? TimeSpan.Zero : said.Duration ?? timeout;

    private Component ToastTitle(UiToastTitle title) => title.Id(Part("title"))[said.Title];

    private Component ToastDescription(UiToastDescription description) => description.Id(Part("description"))[
        said.Message, said.Link is { } link ? [" ", Markup.A.Href(link.Href).Class("ui-toast-link")[link.Label]] : null];

    // A press runs it, and then the toast goes.
    private Component ToastAction(UiToastAction action) => said.Action switch
    {
        { Href: { } href, Label: var words } => action.Href(href)[words],
        { Run: var run, Label: var words } => action.Data("rask-closes", "").OnClick(Pressing(run))[words],
        _ => action,
    };

    private UiToastClose ToastClose(UiToastClose close) => close.Data("rask-dismiss", "").OnClick(Closing());

    // The handlers close over the toast's id and what lives as long as the page: the toaster's close. Over this drawing they
    // would be other handlers after the next draw, and a press made before the page answered would be refused as stale.
    private Action Closing()
    {
        var (id, close) = (said.Id, dismiss);
        return () => close(id);
    }

    private Func<Task> Pressing(Callback run)
    {
        var (id, close) = (said.Id, dismiss);
        return async () =>
        {
            await run.Invoke();
            close(id);
        };
    }

    private Component? ToastIcon() => new ToastIconDrawing(said.Level switch
    {
        ToastLevel.Success => "success",
        ToastLevel.Info => "info",
        ToastLevel.Warning => "warning",
        ToastLevel.Error => "error",
        ToastLevel.Loading => "loading",
        _ => null,
    }).Drawn();
}
