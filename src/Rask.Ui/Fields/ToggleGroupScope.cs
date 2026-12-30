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

    /// <summary>The group's box, the same whether it is bound or not.</summary>
    internal static HTMLDivElement Box(ToggleGroupScope scope, bool vertical, bool several) =>
        Markup.Div.Role("group").Style(string.Create(CultureInfo.InvariantCulture, $"--gap:{scope.Spacing}"))
            .Data(Pairs.Of(
                ("slot", "toggle-group"), ("variant", ToggleLook.Name(scope.Variant)), ("size", ToggleLook.Name(scope.Size)), ("spacing", scope.Spacing.ToString(CultureInfo.InvariantCulture)),
                ("orientation", vertical ? "vertical" : "horizontal"), (vertical ? "vertical" : "horizontal", ""), ("rask-bar", vertical ? "vertical" : "horizontal"),
                Pairs.When(!several, "rask-pressed-one", "")));
}
