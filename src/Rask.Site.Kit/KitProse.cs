namespace Rask.Site.Kit;

/// <summary>Text, as Markdown.</summary>
internal sealed record KitProse(string Markdown, int At) : KitSegment(At);
