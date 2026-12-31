namespace Rask;

/// <summary>shadcn's <c>CarouselItem</c>: one slide, as wide as the carousel unless a class says otherwise.</summary>
public sealed partial class UiCarouselItem : UiPart
{
    private static string Orientation => CarouselScope.Here;
}
