using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>A page that needs a tenant, under <c>RequireTenant</c>.</summary>
[Route("/ui-tenant-guard/printers")]
public sealed partial class TenantGuardPrintersPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => P["Printer list"];
}

/// <summary>The chooser: its sidebar leads to a page that needs a tenant, and to itself.</summary>
[Route("/ui-tenant-guard/partners")]
public sealed partial class TenantGuardPartnersPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.SidebarNav[
            Ui.SidebarGroup.Heading("Package")[Ui.SidebarItem.Href(Routes.TenantGuardPrintersPage())["Printers"]],
            Ui.SidebarItem.Href(Routes.TenantGuardPartnersPage())["Partners"]
        ];
}

// RequireTenant: a link to a page that would send the reader to the chooser is not drawn, nor a group it empties.
public sealed class UiTenantGuardTests
{
    [Fact]
    public void With_no_tenant_the_links_to_pages_that_need_one_and_their_group_are_left_out()
    {
        var services = Services(hasTenant: false);

        var page = Rendered.Visit("/ui-tenant-guard/partners", services);

        page.Shows("Partners");
        page.DoesNotShow("Printers");
        page.DoesNotShow("Package");
    }

    [Fact]
    public void With_a_tenant_every_link_is_drawn()
    {
        var services = Services(hasTenant: true);

        var page = Rendered.Visit("/ui-tenant-guard/partners", services);

        page.Shows("Package");
        page.Shows("Printers");
    }

    [Fact]
    public void A_page_that_needs_a_tenant_sends_the_reader_with_none_to_the_chooser()
    {
        var services = Services(hasTenant: false);

        var page = Rendered.Visit("/ui-tenant-guard/printers", services);

        page.IsAt("/ui-tenant-guard/partners");
    }

    private static ServiceProvider Services(bool hasTenant) =>
        new ServiceCollection()
            .AddSingleton<IUserProvider>(new SignedIn())
            .AddSingleton<ITenantPresence>(new Presence(hasTenant))
            .RequireTenant(chooseAt: Routes.TenantGuardPartnersPage())
            .BuildServiceProvider();

    private sealed class Presence(bool has) : ITenantPresence
    {
        public bool IsIn(IServiceProvider services, ClaimsPrincipal user, object? administration) => has;
    }

    private sealed class SignedIn : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], "test"));

        public event EventHandler? Changed
        {
            add
            {
                // The reader stays signed in for the whole test.
            }

            remove
            {
                // Nothing was subscribed.
            }
        }
    }
}
