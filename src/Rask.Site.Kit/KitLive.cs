namespace Rask.Site.Kit;

/// <summary>An example that runs, over its code.</summary>
internal sealed record KitLive(string Name, string Code, string Room, bool IsBlock, int At) : KitSegment(At);
