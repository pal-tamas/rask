namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>MessageScroller</c>: the box around the messages and the button that goes to their end.</para>
/// </remarks>
public sealed partial class UiMessageScroller : UiBlock
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    // Unseen until the browser has scrolled it to where it opens, as shadcn's is.
    private static HTMLDivElement Root(HTMLDivElement box) => box.Data(Pairs.Of(
        ("rask-messages", MessageScrollerScope.Here.Settings), Pairs.When(MessageScrollerScope.Here.Asked is not null, "rask-messages-go", MessageScrollerScope.Here.Asked), Pairs.When(MessageScrollerScope.Here.IsHeld, "pending-scroll", "")));

    private static IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        var scope = MessageScrollerScope.Here;
        return
        [
            scope.OnScrollable.HasValue ? Hears("rask-messages-scrollable", said => scope.OnScrollable.Invoke(new(said.Contains("start", StringComparison.Ordinal), said.Contains("end", StringComparison.Ordinal)))) : null,
            scope.OnVisibility.HasValue ? Hears("rask-messages-visible", said => Seen(said) is { } seen ? scope.OnVisibility.Invoke(seen) : ValueTask.CompletedTask) : null,
            .. children,
        ];
    }

    private static HTMLInputElement<string> Hears(string field, Func<string, ValueTask> heard) =>
        Input.Value(string.Empty).Type(InputType.Hidden).Data((field, ""), ("rask-unguarded", "")).OnChange(new Callback<string>(heard));

    // [the turn being read or null, "first in sight", …], if that is what a browser sends.
    private static Ui.MessageScrollerVisibility? Seen(string said)
    {
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(said) is System.Text.Json.Nodes.JsonArray { Count: > 0 } all
                ? new((string?)all[0], [.. all.Skip(1).Select(static id => (string)id!)])
                : null;
        }
        catch (Exception why) when (why is System.Text.Json.JsonException or InvalidOperationException or ArgumentNullException)
        {
            return null;
        }
    }
}
