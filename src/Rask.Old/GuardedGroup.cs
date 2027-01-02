using Rask.Core.Routing;

namespace Rask.Old;

/// <summary>A nav group the tenant guard (<c>RequireTenant</c>) empties is left out, heading and all.</summary>
internal static class GuardedGroup
{
    /// <summary>Whether every one of <paramref name="items" /> is a link the guard hides now.</summary>
    /// <param name="items">The group's children.</param>
    internal static bool Empties(IEnumerable<Component?>? items)
    {
        var any = false;
        foreach (var item in items ?? [])
        {
            var hidden = item switch
            {
                UiSidebarItem link => TenantGuard.Hides(link.Href),
                UiNavlistItem link => TenantGuard.Hides(link.Href),
                _ => false,
            };
            if (!hidden)
            {
                return false;
            }

            any = true;
        }

        return any;
    }
}
