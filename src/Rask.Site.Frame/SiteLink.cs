namespace Rask.Site.Frame;

/// <summary>A place the menu or the search leads to: its name, and its address as <see cref="SiteAddress" /> writes them.</summary>
public sealed record SiteLink(string Name, string Address);
