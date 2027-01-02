namespace Rask.Site.Kit;

/// <summary>An example on a page of the kit.</summary>
/// <param name="Name">The example's name: <c>button-demo</c>.</param>
/// <param name="Room">How high its box is and how wide what stands in it, as the page says; empty where it says nothing.</param>
/// <param name="IsBlock">Whether it fills a window of its own, drawn in a frame of the page at its address.</param>
public sealed record KitExampleEntry(string Name, string Room, bool IsBlock);
