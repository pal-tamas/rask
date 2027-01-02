namespace Rask;

/// <summary>shadcn's <c>CarouselPrevious</c>: the button that goes back to the slide before. It can't be pressed where there is none.</summary>
public sealed partial class UiCarouselPrevious : UiButtonBase
{
    private static string Orientation => CarouselScope.Here;

    // The browser knows how many slides fit, and lets it be pressed.
    private protected override bool Off => true;

    private protected override (string Name, string? Value)[] Asks => [("data-rask-slides-go", "previous")];
}
