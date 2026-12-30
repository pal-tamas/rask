using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authorization;
using Rask.Core.Routing;

namespace Rask.Core.Tests.Authorization;

// RequireTenant: a signed-in reader with no tenant is sent to the chooser, where [Authorize] is asked.
public sealed class TenantGuardTests
{
    [Fact]
    public async Task A_signed_in_reader_with_no_tenant_is_sent_to_the_chooser()
    {
        var services = Services(hasTenant: false);

        var result = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PrintersPage)], SignedIn());

        Assert.Equal((RouteAuthorizationOutcome.Redirect, "/partners"), (result.Outcome, result.RedirectTo));
    }

    [Fact]
    public async Task A_reader_with_a_tenant_opens_the_page()
    {
        var services = Services(hasTenant: true);

        var result = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PrintersPage)], SignedIn());

        Assert.Equal(RouteAuthorizationOutcome.Allow, result.Outcome);
    }

    [Fact]
    public async Task A_page_without_a_tenant_and_the_chooser_itself_open_with_none()
    {
        var services = Services(hasTenant: false);

        var without = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(SuppliersPage)], SignedIn());
        var chooser = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PartnersPage)], SignedIn());

        Assert.Equal((RouteAuthorizationOutcome.Allow, RouteAuthorizationOutcome.Allow), (without.Outcome, chooser.Outcome));
    }

    [Fact]
    public async Task A_reader_who_is_not_signed_in_is_asked_by_the_pages_own_rule_alone()
    {
        var services = Services(hasTenant: false);

        var open = await RouteAuthorizationGuard.Evaluate(services, [typeof(SignInPage)], Anonymous());
        var guarded = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PrintersPage)], Anonymous());

        Assert.Equal((RouteAuthorizationOutcome.Allow, RouteAuthorizationOutcome.Challenge), (open.Outcome, guarded.Outcome));
    }

    [Fact]
    public async Task An_app_that_requires_no_tenant_is_not_guarded()
    {
        var services = new ServiceCollection().AddLogging().AddAuthorizationCore()
            .AddSingleton<ITenantPresence>(new Presence(false)).BuildServiceProvider();

        var result = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PrintersPage)], SignedIn());

        Assert.Equal(RouteAuthorizationOutcome.Allow, result.Outcome);
    }

    [Fact]
    public async Task The_administration_tenant_named_is_what_counts_as_none()
    {
        var presence = new Presence(false);
        var services = new ServiceCollection().AddLogging().AddAuthorizationCore()
            .AddSingleton<ITenantPresence>(presence)
            .RequireTenant(new RouteUrl("/partners", PageType: typeof(PartnersPage)), administration: 1)
            .BuildServiceProvider();

        var result = await RouteAuthorizationGuard.Evaluate(services, [typeof(AppLayout), typeof(PrintersPage)], SignedIn());

        Assert.Equal((RouteAuthorizationOutcome.Redirect, (object?)1), (result.Outcome, presence.Administration));
    }

    private static IServiceProvider Services(bool hasTenant) =>
        new ServiceCollection().AddLogging().AddAuthorizationCore()
            .AddSingleton<ITenantPresence>(new Presence(hasTenant))
            .RequireTenant(new RouteUrl("/partners", PageType: typeof(PartnersPage)))
            .BuildServiceProvider();

    private static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    private static ClaimsPrincipal SignedIn() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], "TestAuth"));

    private sealed class Presence(bool has) : ITenantPresence
    {
        public object? Administration { get; private set; }

        public bool IsIn(IServiceProvider services, ClaimsPrincipal user, object? administration)
        {
            Administration = administration;
            return has;
        }
    }

    [Authorize]
    private sealed class AppLayout : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class PrintersPage : Component
    {
        protected override Component? Render() => this;
    }

    [WithoutTenant]
    private sealed class SuppliersPage : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class PartnersPage : Component
    {
        protected override Component? Render() => this;
    }

    private sealed class SignInPage : Component
    {
        protected override Component? Render() => this;
    }
}
