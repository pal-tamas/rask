namespace Rask;

/// <summary>What the parts of a list of messages need of the provider around them.</summary>
internal sealed record MessageScrollerScope(string Settings, bool IsHeld, string? Asked, Callback<Ui.MessageScrollerScrollable> OnScrollable, Callback<Ui.MessageScrollerVisibility> OnVisibility)
{
    internal static MessageScrollerScope Here => Context.Get<MessageScrollerScope>() ?? new("{}", true, null, default, default);
}
