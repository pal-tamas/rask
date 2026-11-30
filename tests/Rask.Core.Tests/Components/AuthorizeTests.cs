using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Live;

#pragma warning disable RASK014 // test harness instantiates StubComponent directly

namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

// The headless Authorize component selects exactly one of three slots (Authorized / NotAuthorized /
// Authorizing) off the current user (IUserProvider), plus optional role/policy gating. These pin that selection. The
// gate is built INSIDE a render delegate so its generated factory runs under a live render context
// (which fires OnMount/OnPropsChangedAsync) — building it eagerly would skip the lifecycle.
public partial class AuthorizeTests
{
    [Fact]
    public void Anonymous_without_not_authorized_renders_nothing()
    {
        var html = Render(Anonymous(), () => Authorize.Authorized(_ => Span["AUTHED"]));

        Assert.DoesNotContain("AUTHED", html);
        Assert.DoesNotContain("DENIED", html);
    }

    [Fact]
    public void Anonymous_renders_not_authorized_slot()
    {
        var html = Render(Anonymous(),
            () => Authorize.Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]));

        Assert.Contains("DENIED", html);
        Assert.DoesNotContain("AUTHED", html);
    }

    [Fact]
    public void Authenticated_renders_authorized_slot()
    {
        var html = Render(User("alice"),
            () => Authorize.Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]));

        Assert.Contains("AUTHED", html);
        Assert.DoesNotContain("DENIED", html);
    }

    [Fact]
    public void Authenticated_no_authorized_slot_renders_children_shorthand()
    {
        // Authorize(Roles: "...")[ content ] — the children indexer is the authorized branch.
        var html = Render(User("alice"), () => Authorize[Span["CHILD"]]);

        Assert.Contains("CHILD", html);
    }

    [Fact]
    public void Authorized_delegate_receives_current_principal()
    {
        // The delegate form is handed the signed-in principal, so authorized markup can read the user
        // (e.g. a greeting) without injecting IUserProvider or subscribing to Changed.
        var html = Render(User("alice"),
            () => Authorize.Authorized(user => Span[$"Hi {user.Identity!.Name}"]));

        Assert.Contains("Hi alice", html);
    }

    [Fact]
    public void Anonymous_does_not_invoke_authorized_delegate()
    {
        // Denied gate must not run the authorized delegate (it would NRE on the anonymous identity).
        var html = Render(Anonymous(),
            () => Authorize
                .Authorized(user => Span[user.Identity!.Name!.ToUpperInvariant()])
                .NotAuthorized(Span["DENIED"]));

        Assert.Contains("DENIED", html);
    }

    [Fact]
    public void Role_match_renders_authorized()
    {
        var html = Render(User("root", "admin"),
            () => Authorize.Role("admin").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]));

        Assert.Contains("AUTHED", html);
    }

    [Fact]
    public void Role_miss_renders_not_authorized()
    {
        var html = Render(User("alice", "user"),
            () => Authorize.Role("admin").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]));

        Assert.Contains("DENIED", html);
        Assert.DoesNotContain("AUTHED", html);
    }

    [Fact]
    public void Any_of_roles_matches_on_either()
    {
        var html = Render(User("alice", "editor"),
            () => Authorize.Roles("admin", "editor").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]));

        Assert.Contains("AUTHED", html);
    }

    [Fact]
    public void A_gate_that_stops_naming_a_role_lets_any_signed_in_user_through_again()
    {
        var sp = new ServiceCollection().AddSingleton(User("alice", "user")).BuildServiceProvider();
        var host = new RoleSwitchHost { AdminOnly = true };
        Assert.Contains("DENIED", RenderAgain(host, sp), StringComparison.Ordinal);

        host.AdminOnly = false;
        var html = RenderAgain(host, sp);

        Assert.Contains("AUTHED", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DENIED", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gate_that_names_other_roles_on_the_next_render_checks_those()
    {
        var sp = new ServiceCollection().AddSingleton(User("alice", "editor")).BuildServiceProvider();
        var host = new RoleSwitchHost { AdminOnly = true, Editors = true };
        Assert.Contains("DENIED", RenderAgain(host, sp), StringComparison.Ordinal);

        host.AdminOnly = false;
        var html = RenderAgain(host, sp);

        Assert.Contains("AUTHED", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Provider_loading_renders_authorizing_slot()
    {
        var html = Render(new LoadingUser(),
            () => Authorize
                .Authorized(_ => Span["AUTHED"])
                .NotAuthorized(Span["DENIED"])
                .Authorizing(Span["LOADING"]));

        Assert.Contains("LOADING", html);
        Assert.DoesNotContain("AUTHED", html);
        Assert.DoesNotContain("DENIED", html);
    }

    [Fact]
    public void Policy_allow_renders_authorized()
    {
        var html = Render(User("root", "admin"),
            () => Authorize.Policy("admins-only").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]),
            WithAdminsPolicy);

        Assert.Contains("AUTHED", html);
    }

    [Fact]
    public void Policy_deny_renders_not_authorized()
    {
        var html = Render(User("alice", "user"),
            () => Authorize.Policy("admins-only").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"]),
            WithAdminsPolicy);

        Assert.Contains("DENIED", html);
        Assert.DoesNotContain("AUTHED", html);
    }

    // Register the policy provider (real) but override the authorization service with a synchronous
    // role evaluator, so the policy verdict resolves within the single test render frame. (The real
    // DefaultAuthorizationService completes on a continuation; in a live session that triggers a
    // re-render, but a one-shot RenderAsLiveRoot would only capture the pre-resolution frame.)
    private static void WithAdminsPolicy(IServiceCollection services)
    {
        services.AddAuthorizationCore(o => o.AddPolicy("admins-only", p => p.RequireRole("admin")));
        services.AddSingleton<IAuthorizationService>(new SyncRoleAuthz());
    }

    private static string Render(IUserProvider provider, Func<Component> gate,
        Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection().AddSingleton(provider);
        configure?.Invoke(services);
        var sp = services.BuildServiceProvider();
        return new StubComponent(gate).RenderAsLiveRoot(sp);
    }

    // One live render driven the way a parent whose own props moved drives it, so the host re-executes Render() and
    // the gate comes back as the same instance through its chain (BuilderResetTests).
    private static string RenderAgain(Component host, IServiceProvider sp)
    {
        using var ctx = LiveRenderContext.Begin(host, sp);
        var resolved = ctx.GetOrCreate(_ => host);
        LiveRenderContext.NotifyParameters(resolved, propsChanged: true);
        return resolved.ToHtml();
    }

    private sealed partial class RoleSwitchHost : Component
    {
        internal bool AdminOnly;
        internal bool Editors;

        protected override Component? Render() =>
            Div[
                AdminOnly
                    ? Authorize.Role("admin").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
                    : Editors
                        ? Authorize.Roles("admin", "editor").Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
                        : Authorize.Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
            ];
    }

    private static IUserProvider Anonymous() => new FixedUser(new ClaimsPrincipal(new ClaimsIdentity()));

    private static IUserProvider User(string name, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name) };
        foreach (var r in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, r));
        }

        return new FixedUser(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")));
    }

    private sealed class FixedUser(ClaimsPrincipal principal) : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = principal;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class LoadingUser : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = new(new ClaimsIdentity());
        public bool IsLoading => true;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    // Synchronous role-requirement evaluator — faithful to RequireRole policies but completes inline.
    private sealed class SyncRoleAuthz : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            foreach (var req in requirements)
            {
                if (req is RolesAuthorizationRequirement roles
                    && !roles.AllowedRoles.Any(user.IsInRole))
                {
                    return Task.FromResult(AuthorizationResult.Failed());
                }
            }

            return Task.FromResult(AuthorizationResult.Success());
        }

        // Not used by Authorize (it resolves the policy via IAuthorizationPolicyProvider first).
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            throw new NotSupportedException();
    }
}
