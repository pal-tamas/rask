namespace Rask;

/// <summary>shadcn's <c>CarouselNext</c>: the button that goes on to the next slide. It can't be pressed where there is none.</summary>
public sealed partial class UiCarouselNext : UiButtonBase
{
    private static string Orientation => CarouselScope.Here;

    // The browser knows how many slides fit, and lets it be pressed.
    private protected override bool Off => true;

    private protected override (string Name, string? Value)[] Asks => [("data-rask-slides-go", "next")];
}
