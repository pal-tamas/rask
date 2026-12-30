using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask;

/// <summary>A row of a sidebar that leads somewhere: it is lit while its page is on screen.</summary>
public abstract partial class UiSidebarRow : UiSidebarPress
{
    private RouteState? _route;

    /// <summary>Whether it is the page on screen. Unset, a link knows by its address; say it for a page beneath it.</summary>
    public bool? IsActive { get; set; }

    private protected abstract string SizeName { get; }

    private bool IsLit => IsActive ?? (Goal is { PageType: not null } page && NavLink.Shows(page, NavLinkMatch.Exact));

    /// <inheritdoc />
    protected override Task OnMount()
    {
        _route = LiveRenderContext.Current?.Services?.GetService<RouteState>();
        if (_route is not null)
        {
            _route.Changed += StateHasChanged;
        }

        return base.OnMount();
    }

    /// <inheritdoc />
    protected override Task OnUnmount()
    {
        if (_route is not null)
        {
            _route.Changed -= StateHasChanged;
        }

        return base.OnUnmount();
    }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        data["size"] = SizeName;
        if (IsLit)
        {
            data["active"] = "";
            if (Goal is not null)
            {
                aria["current"] = "page";
            }
        }
    }
}
