namespace Rask.Site.Frame;

/// <summary>A section of a page, for "On This Page": its level (2 or 3), the id a link goes to, and its text.</summary>
public sealed record SiteHeading(int Level, string Id, string Text);
