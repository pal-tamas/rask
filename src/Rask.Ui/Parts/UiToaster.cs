using Rask.Core.Components;
using Rask.Core.Messaging;

namespace Rask;

/// <summary>shadcn's <c>Toaster</c>: where the app's toasts are shown. Once, in the layout; a toast is said with <c>Toast.Show("…")</c>, from anywhere.</summary>
public sealed partial class UiToaster : Component
{
    private (IReadOnlyList<ToastMessage> Messages, Action<int> Dismiss) _shown = ([], static _ => { });

    /// <summary>How long a toast that doesn't say so itself is shown; five seconds when unset. Zero keeps each until it is closed.</summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>How many are seen at once; three when unset. The ones before them are there again as those go.</summary>
    public int? Limit { get; set; }

    /// <summary>Where they stand, the bottom right when unset: <c>Ui.Toaster.Position(Ui.ToasterPosition.TopCenter)</c>. At the top they come from above, and a finger puts them away upwards.</summary>
    public Ui.ToasterPosition? Position { get; set; }

    private ToastOutlet Outlet(Func<Component> drawn)
    {
        var outlet = ToastOutlet.Template((messages, dismiss) =>
        {
            _shown = (messages, dismiss);
            return drawn();
        });
        // The browser counts, and holds while the reader is at them; and the place stays, so that one that comes changes nothing beside it.
        (outlet.TemplateTimes, outlet.TemplateKeepsItsPlace) = (true, true);
        return outlet;
    }

    private Component Scoped(Component whole) => Context.Provide(new ToasterScope(Limit ?? 3, Position))[whole];

    // The newest first, which is also what a screen reader and the Tab key meet first.
    private Component ToastList() => Markup.Fragment[
        _shown.Messages.Reverse().Select((message, index) => (Component?)ToastCard.Said(message).Index(index).Shows(Timeout ?? TimeSpan.FromSeconds(5)).Dismiss(_shown.Dismiss).Key(message.Id)),
        // What went wrong is said at once, whatever is being read out. It goes with the toasts, into the dialog that is open over the page.
        Markup.Div.Key("said").Class("ui-toast-said").Data("rask-toaster-said", "")[
            _shown.Messages.Where(static m => m.Level is ToastLevel.Error).Select(static m => (Component?)Markup.Div.Key(m.Id).Role("alert").Aria("atomic", "true")[m.Title, " ", m.Message])]
    ];
}
