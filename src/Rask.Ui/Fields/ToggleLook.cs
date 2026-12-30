namespace Rask;

/// <summary>The classes of a toggle, alone and in a group.</summary>
internal static class ToggleLook
{
    internal static string Of(Ui.ToggleVariant? variant, Ui.ToggleSize? size) => string.Join(' ', UiLook.Toggle,
        variant is Ui.ToggleVariant.Outline ? UiLook.ToggleVariantOutline : UiLook.ToggleVariantDefault,
        size switch { Ui.ToggleSize.Sm => UiLook.ToggleSizeSm, Ui.ToggleSize.Lg => UiLook.ToggleSizeLg, _ => UiLook.ToggleSizeDefault });

    internal static string Name(Ui.ToggleVariant? variant) => variant is Ui.ToggleVariant.Outline ? "outline" : "default";

    internal static string Name(Ui.ToggleSize? size) => size switch { Ui.ToggleSize.Sm => "sm", Ui.ToggleSize.Lg => "lg", _ => "default" };

    /// <summary>A toggle alone, bound or not; <paramref name="turn" /> is null for one that can't be pressed.</summary>
    internal static HTMLButtonElement Button(string? id, string? own, Ui.ToggleVariant? variant, Ui.ToggleSize? size, bool pressed, Func<Task>? turn) =>
        Drawn(Markup.Button.Type(Rask.Core.ButtonType.Button).Id(id).Class(Of(variant, size), own).Disabled(turn is null)
            .Data(("slot", "toggle"), ("rask-pressed", pressed ? "true" : "false")).Aria("pressed", pressed ? "true" : "false"), turn);

    private static HTMLButtonElement Drawn(HTMLButtonElement button, Func<Task>? turn) => turn is null ? button : button.OnClick(turn);
}
