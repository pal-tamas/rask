namespace Rask;

/// <summary>shadcn's <c>CarouselContent</c>: the row its slides stand in, looked at through the carousel. A class on it is the row's.</summary>
public sealed partial class UiCarouselContent : UiBlock
{
    private static string Orientation => CarouselScope.Here;

    private static HTMLDivElement CarouselRef(HTMLDivElement view) => view.Data("rask-slides-view", Orientation);
}
