namespace Rask;

/// <summary>The classes of a toggle, alone and in a group.</summary>
internal static class ToggleLook
{
    internal static string Of(Ui.ToggleVariant? variant, Ui.ToggleSize? size) => string.Join(' ', UiLook.Toggle,
        variant is Ui.ToggleVariant.Outline ? UiLook.ToggleVariantOutline : UiLook.ToggleVariantDefault,
        size switch { Ui.ToggleSize.Sm => UiLook.ToggleSizeSm, Ui.ToggleSize.Lg => UiLook.ToggleSizeLg, _ => UiLook.ToggleSizeDefault });

    internal static string Name(Ui.ToggleVariant? variant) => variant is Ui.ToggleVariant.Outline ? "outline" : "default";

    internal static string Name(Ui.ToggleSize? size) => size switch { Ui.ToggleSize.Sm => "sm", Ui.ToggleSize.Lg => "lg", _ => "default" };
}
