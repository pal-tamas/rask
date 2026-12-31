namespace Rask;

public static partial class Ui
{
    /// <summary>Where a carousel stands, as <c>OnSelect</c> hears it.</summary>
    /// <param name="SelectedScrollSnap">Which of its places it rests at, the first being 0.</param>
    /// <param name="ScrollSnapCount">How many places it has: one for each slide, and fewer where several slides are seen at once.</param>
    public sealed record CarouselApi(int SelectedScrollSnap, int ScrollSnapCount);
}
