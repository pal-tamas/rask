namespace Rask;

public static partial class Ui
{
    /// <summary>Scrolls a list of messages from the page: shadcn's <c>useMessageScroller</c>. Make it in a field, as an <c>ElementRef</c>, and hand it to the provider with <c>.Ref(…)</c>.</summary>
    /// <example>
    ///     <code>
    /// private readonly Ui.MessageScrollerRef _scroller = new();
    ///
    /// Ui.MessageScrollerProvider.Ref(_scroller)[
    ///     Ui.Button.OnClick(() =&gt; _scroller.ScrollToMessage("question-2"))["Jump to the question"],
    ///     Ui.MessageScroller[…]
    /// ]
    ///     </code>
    /// </example>
    public sealed class MessageScrollerRef
    {
        private int _turn;

        /// <summary>What the browser is asked for: a new number is a new wish.</summary>
        internal string? Asked { get; private set; }

        /// <summary>Goes to the last message.</summary>
        public void ScrollToEnd(bool smooth = false) => Ask("end", null, null, null, smooth);

        /// <summary>Goes to the first message.</summary>
        public void ScrollToStart(bool smooth = false) => Ask("start", null, null, null, smooth);

        /// <summary>Goes to the item with that <c>MessageId</c>. One that is not there yet is gone to once the first messages are.</summary>
        /// <param name="messageId">The message.</param>
        /// <param name="align">Where in the box it is brought to.</param>
        /// <param name="scrollMargin">Room kept over it, in pixels; the provider's when unset.</param>
        /// <param name="smooth">Whether the way there is seen.</param>
        public void ScrollToMessage(string messageId, MessageScrollerAlign align = MessageScrollerAlign.Start, int? scrollMargin = null, bool smooth = false) => Ask("message", messageId, align, scrollMargin, smooth);

        private void Ask(string to, string? id, MessageScrollerAlign? align, int? scrollMargin, bool smooth)
        {
            var wish = new System.Text.Json.Nodes.JsonObject { ["to"] = to, ["behavior"] = smooth ? "smooth" : "auto" };
            if (id is not null)
            {
                wish["id"] = id;
            }

            if (scrollMargin is { } margin)
            {
                wish["scrollMargin"] = margin;
            }

            if (align is { } place)
            {
                wish["align"] = place switch { MessageScrollerAlign.Center => "center", MessageScrollerAlign.End => "end", MessageScrollerAlign.Nearest => "nearest", _ => "start" };
            }

            Asked = string.Create(CultureInfo.InvariantCulture, $"{++_turn} {wish.ToJsonString()}");
        }
    }
}
