namespace Rask;

/// <summary>Base UI's <c>Toggle</c>: a button that stays pressed. The runtime says it is before its answer comes.</summary>
internal static class TogglePrimitive
{
    /// <summary>The button; with nothing to turn, one that can't be pressed.</summary>
    internal static HTMLButtonElement Root(string? id, bool pressed, Func<Task>? turn)
    {
        var button = Markup.Button.Type(Rask.Core.ButtonType.Button).Id(id).Disabled(turn is null).Data("rask-pressed", pressed ? "true" : "false").Aria("pressed", pressed ? "true" : "false");
        return turn is null ? button : button.OnClick(turn);
    }
}
