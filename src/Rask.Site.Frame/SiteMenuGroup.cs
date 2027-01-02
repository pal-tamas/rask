namespace Rask.Site.Frame;

/// <summary>A heading of the menu and the pages under it, in the order they are read.</summary>
public sealed record SiteMenuGroup(string Title, IReadOnlyList<SiteLink> Links);
