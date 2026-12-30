namespace Rask;

/// <summary>What a group of toggles tells its items: their look, which are pressed, and what a press does.</summary>
internal sealed record ToggleGroupScope(Ui.ToggleVariant? Variant, Ui.ToggleSize? Size, int Spacing, bool Disabled, IReadOnlyList<object?> Pressed, Func<object?, Task> Press)
{
    internal static ToggleGroupScope? Here => Context.Get<ToggleGroupScope>();

    /// <summary>What is pressed once <paramref name="value" /> was: of one it is let go or takes the other's place, of several it is added or taken out.</summary>
    internal static object?[] After(IReadOnlyList<object?> pressed, object? value, bool several) => (pressed.Contains(value), several) switch
    {
        (true, _) => [.. pressed.Where(held => !Equals(held, value))],
        (_, true) => [.. pressed, value],
        _ => [value],
    };

    /// <summary>What the runtime reads of the row: one stop of the Tab key, of which one is pressed or several.</summary>
    internal static HTMLDivElement Row(bool vertical, bool several) => Markup.Div.Data(Pairs.Of(("rask-bar", vertical ? "vertical" : "horizontal"), Pairs.When(!several, "rask-pressed-one", "")));
}
