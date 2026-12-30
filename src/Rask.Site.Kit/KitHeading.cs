namespace Rask.Site.Kit;

/// <summary>A section of a page: its words, the id a link goes to, and how deep it stands, 2 or 3.</summary>
public sealed record KitHeading(int Level, string Id, string Text);
