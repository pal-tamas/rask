namespace Rask;

/// <summary>What the parts of a sidebar need of its provider: whether it is open.</summary>
internal sealed record SidebarScope(bool Open)
{
    internal static SidebarScope? Here => Context.Get<SidebarScope>();
}
