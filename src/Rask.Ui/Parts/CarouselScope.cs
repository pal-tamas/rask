namespace Rask;

/// <summary>What the parts of a carousel need of it: which way its slides lie.</summary>
internal sealed record CarouselScope(string Orientation)
{
    internal static string Here => Context.Get<CarouselScope>()?.Orientation ?? "horizontal";
}
