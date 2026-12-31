namespace Rask;

/// <summary>shadcn's <c>MessageScrollerProvider</c>: how a list of messages scrolls. It draws nothing; the list, its buttons and what moves it stand anywhere inside.</summary>
public sealed partial class UiMessageScrollerProvider : Component
{
    /// <summary>Whether the list follows its end while the reader is there and an answer is being written. Off when unset.</summary>
    public bool? AutoScroll { get; set; }

    /// <summary>Where the list opens. <c>End</c> when unset.</summary>
    public Ui.MessageScrollerPosition? DefaultScrollPosition { get; set; }

    /// <summary>How near to an end, in pixels, is at that end. 8 when unset.</summary>
    public int? ScrollEdgeThreshold { get; set; }

    /// <summary>How much of the message before an anchor stays in sight over it, in pixels. 64 when unset.</summary>
    public int? ScrollPreviousItemPeek { get; set; }

    /// <summary>Room kept over a message that is scrolled to, in pixels. 0 when unset.</summary>
    public int? ScrollMargin { get; set; }

    /// <summary>What the page scrolls the list with.</summary>
    public Ui.MessageScrollerApi? Api { get; set; }

    /// <summary>Runs when the list can be scrolled another way than before.</summary>
    public Callback<Ui.MessageScrollerScrollable> OnScrollableChange { get; set; }

    /// <summary>Runs when other messages are seen.</summary>
    public Callback<Ui.MessageScrollerVisibility> OnVisibilityChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    // The settings by shadcn's own names, which its script reads; what is not said is not there.
    private string Settings
    {
        get
        {
            var said = new System.Text.Json.Nodes.JsonObject();
            Say("autoScroll", AutoScroll);
            Say("defaultScrollPosition", DefaultScrollPosition switch { Ui.MessageScrollerPosition.Start => "start", Ui.MessageScrollerPosition.LastAnchor => "last-anchor", _ => null });
            Say("scrollEdgeThreshold", ScrollEdgeThreshold);
            Say("scrollPreviousItemPeek", ScrollPreviousItemPeek);
            Say("scrollMargin", ScrollMargin);
            return said.ToJsonString();

            void Say(string name, System.Text.Json.Nodes.JsonNode? value)
            {
                if (value is not null)
                {
                    said[name] = value;
                }
            }
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Context.Provide(new MessageScrollerScope(Settings, DefaultScrollPosition != Ui.MessageScrollerPosition.Start, Api?.Asked, OnScrollableChange, OnVisibilityChange))[Children ?? []];
}
