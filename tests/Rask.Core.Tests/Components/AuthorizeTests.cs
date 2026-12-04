using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Live;

#pragma warning disable RASK014 // test harness instantiates StubComponent directly

namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

// The headless Authorize gate shows its content to the user its rule admits, and otherwise exactly one of NotSignedIn /
// Forbidden (NotAuthorized standing in for either) / Checking. The rule is a sign-in, roles, or an aggregate write's own
// [Authorize] (OperationRules, seeded here as the generator seeds it at start-up). The gate is built INSIDE a render
// delegate so its entry runs under a live render context (which fires OnMount/OnUpdated) — building it eagerly would
// skip the lifecycle.
public partial class AuthorizeTests
{
    public AuthorizeTests()
    {
        OperationRules.Declare(typeof(Product), new Dictionary<string, IAuthorizeData[]>
        {
            ["Mark"] = [new AuthorizeAttribute("owns-it")],
            ["Delete"] = [new AuthorizeAttribute { Roles = "admin" }],
        });
        OperationRules.Declare(typeof(Supplier), new Dictionary<string, IAuthorizeData[]>
        {
            ["Create"] = [new AuthorizeAttribute { Roles = "buyer" }],
            ["List"] = [],
        });
    }

    [Fact]
    public void An_omitted_slot_renders_nothing_for_an_anonymous_visitor()
    {
        var gate = () => Authorize().Authorized(_ => Span["AUTHED"]);

        var html = Render(Anonymous(), gate);

        Assert.DoesNotContain("AUTHED", html);
        Assert.DoesNotContain("DENIED", html);
    }

    [Fact]
    public void An_anonymous_visitor_sees_the_NotSignedIn_slot()
    {
        var gate = () => Authorize().Authorized(_ => Span["AUTHED"]).NotSignedIn[Span["SIGN IN"]].Forbidden[Span["FORBIDDEN"]];

        var html = Render(Anonymous(), gate);

        Assert.Contains("SIGN IN", html);
        Assert.DoesNotContain("FORBIDDEN", html);
        Assert.DoesNotContain("AUTHED", html);
    }

    [Fact]
    public void A_signed_in_user_sees_the_authorized_slot()
    {
        var gate = () => Authorize().Authorized(_ => Span["AUTHED"]).NotSignedIn[Span["SIGN IN"]];

        var html = Render(User("alice"), gate);

        Assert.Contains("AUTHED", html);
        Assert.DoesNotContain("SIGN IN", html);
    }

    [Fact]
    public void The_content_in_the_indexer_is_what_an_admitted_user_sees()
    {
        var gate = () => Authorize()[Span["CHILD"]];

        var html = Render(User("alice"), gate);

        Assert.Contains("CHILD", html);
    }

    [Fact]
    public void The_authorized_slot_is_handed_the_current_user()
    {
        var gate = () => Authorize().Authorized(user => Span[$"Hi {user.Identity!.Name}"]);

        var html = Render(User("alice"), gate);

        Assert.Contains("Hi alice", html);
    }

    [Fact]
    public void A_refused_visitor_never_runs_the_authorized_slot()
    {
        var gate = () => Authorize()
            .Authorized(user => Span[user.Identity!.Name!.ToUpperInvariant()])
            .NotSignedIn[Span["DENIED"]];

        var html = Render(Anonymous(), gate);

        Assert.Contains("DENIED", html);
    }

    [Fact]
    public void A_slots_indexer_hands_the_gate_back_so_its_own_content_follows()
    {
        Func<Component> gate = () => Authorize(Role.Admin).Forbidden[Span["FORBIDDEN"]][Span["ADMIN PANEL"]];

        var admin = Render(User("root", "admin"), gate);
        var user = Render(User("ann", "user"), gate);

        Assert.Contains("ADMIN PANEL", admin);
        Assert.DoesNotContain("FORBIDDEN", admin);
        Assert.Contains("FORBIDDEN", user);
        Assert.DoesNotContain("ADMIN PANEL", user);
    }

    [Fact]
    public void A_user_in_the_role_is_admitted()
    {
        var gate = () => Authorize(Role.Admin).Authorized(_ => Span["AUTHED"]).Forbidden[Span["FORBIDDEN"]];

        var html = Render(User("root", "admin"), gate);

        Assert.Contains("AUTHED", html);
    }

    [Fact]
    public void A_signed_in_user_outside_the_role_sees_the_Forbidden_slot()
    {
        var gate = () => Authorize(Role.Admin).Authorized(_ => Span["AUTHED"]).NotSignedIn[Span["SIGN IN"]].Forbidden[Span["FORBIDDEN"]];

        var html = Render(User("alice", "user"), gate);

        Assert.Contains("FORBIDDEN", html);
        Assert.DoesNotContain("SIGN IN", html);
        Assert.DoesNotContain("AUTHED", html);
    }

    [Fact]
    public void An_anonymous_visitor_of_a_role_gate_sees_the_NotSignedIn_slot()
    {
        var gate = () => Authorize(Role.Admin).NotSignedIn[Span["SIGN IN"]].Forbidden[Span["FORBIDDEN"]];

        var html = Render(Anonymous(), gate);

        Assert.Contains("SIGN IN", html);
        Assert.DoesNotContain("FORBIDDEN", html);
    }

    [Fact]
    public void NotAuthorized_stands_in_for_either_refusal_whose_slot_is_not_given()
    {
        var gate = () => Authorize(Role.Admin).NotAuthorized(Span["DENIED"]);

        var anonymous = Render(Anonymous(), gate);
        var outsider = Render(User("alice", "user"), gate);

        Assert.Contains("DENIED", anonymous);
        Assert.Contains("DENIED", outsider);
    }

    [Fact]
    public void Any_one_of_comma_separated_roles_admits()
    {
        var gate = () => Authorize(Role.Admin, new Role("editor")).Authorized(_ => Span["AUTHED"]).Forbidden[Span["FORBIDDEN"]];

        var html = Render(User("alice", "editor"), gate);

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
    public void An_operation_with_no_resource_asks_the_writes_own_roles()
    {
        var gate = () => Authorize<Supplier>(nameof(Supplier.Create)).Authorized(_ => Span["NEW"]).Forbidden[Span["FORBIDDEN"]];

        var buyer = Render(User("bea", "buyer"), gate);
        var clerk = Render(User("carl", "clerk"), gate);

        Assert.Contains("NEW", buyer);
        Assert.Contains("FORBIDDEN", clerk);
    }

    [Fact]
    public void An_operation_whose_write_asks_nothing_admits_an_anonymous_visitor()
    {
        var gate = () => Authorize<Supplier>("List")[Span["SUPPLIERS"]];

        var html = Render(Anonymous(), gate);

        Assert.Contains("SUPPLIERS", html);
    }

    [Fact]
    public void An_operation_on_a_resource_whose_policy_succeeds_shows_the_content()
    {
        var product = new Product("alice");
        var gate = () => Authorize(product, nameof(Product.Mark)).Authorized(_ => Span["MARK"]).Forbidden[Span["FORBIDDEN"]];

        var html = Render(User("alice"), gate, WithOwnerPolicy);

        Assert.Contains("MARK", html);
        Assert.DoesNotContain("FORBIDDEN", html);
    }

    [Fact]
    public void An_operation_on_a_resource_whose_policy_fails_shows_the_Forbidden_slot()
    {
        var product = new Product("alice");
        var gate = () => Authorize(product, nameof(Product.Mark)).Authorized(_ => Span["MARK"]).Forbidden[Span["FORBIDDEN"]];

        var html = Render(User("bob"), gate, WithOwnerPolicy);

        Assert.Contains("FORBIDDEN", html);
        Assert.DoesNotContain("MARK", html);
    }

    [Fact]
    public void An_operation_on_a_resource_asks_the_roles_its_write_names()
    {
        var product = new Product("alice");
        var gate = () => Authorize(product, nameof(Product.Delete)).Authorized(_ => Span["DELETE"]).Forbidden[Span["FORBIDDEN"]];

        var owner = Render(User("alice"), gate);
        var admin = Render(User("root", "admin"), gate);

        Assert.Contains("FORBIDDEN", owner);
        Assert.Contains("DELETE", admin);
    }

    [Fact]
    public void The_Checking_slot_shows_while_a_policy_is_still_being_asked()
    {
        var product = new Product("alice");
        var gate = () => Authorize(product, nameof(Product.Mark))
            .Authorized(_ => Span["MARK"])
            .Forbidden[Span["FORBIDDEN"]]
            .Checking[Span["CHECKING"]];

        var html = Render(User("alice"), gate, WithPendingPolicy);

        Assert.Contains("CHECKING", html);
        Assert.DoesNotContain("MARK", html);
        Assert.DoesNotContain("FORBIDDEN", html);
    }

    [Fact]
    public void The_Checking_slot_shows_while_the_user_is_still_loading()
    {
        var gate = () => Authorize()
            .Authorized(_ => Span["AUTHED"])
            .NotSignedIn[Span["SIGN IN"]]
            .Checking[Span["CHECKING"]];

        var html = Render(new LoadingUser(), gate);

        Assert.Contains("CHECKING", html);
        Assert.DoesNotContain("AUTHED", html);
        Assert.DoesNotContain("SIGN IN", html);
    }

    [Fact]
    public void A_named_policy_step_is_asked_on_top_of_the_sign_in()
    {
        var gate = () => Authorize().Policy("admins-only").Authorized(_ => Span["AUTHED"]).Forbidden[Span["FORBIDDEN"]];

        var admin = Render(User("root", "admin"), gate, WithAdminsPolicy);
        var user = Render(User("alice", "user"), gate, WithAdminsPolicy);

        Assert.Contains("AUTHED", admin);
        Assert.Contains("FORBIDDEN", user);
    }

    [Fact]
    public void An_unknown_operation_names_the_writes_the_aggregate_has()
    {
        var gate = () => Authorize<Supplier>("Fly");

        var error = Assert.Throws<ArgumentException>(() => gate());

        Assert.Contains("Create", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_gate_shows_what_the_new_user_may_see_once_the_user_changes()
    {
        var provider = new SwitchableUser(new ClaimsPrincipal(new ClaimsIdentity()));
        var sp = new ServiceCollection().AddSingleton<IUserProvider>(provider).BuildServiceProvider();
        var host = new UserSwitchHost { Gate = () => Authorize().Authorized(_ => Span["AUTHED"]).NotSignedIn[Span["SIGN IN"]] };
        Assert.Contains("SIGN IN", RenderAgain(host, sp), StringComparison.Ordinal);

        provider.Become(Principal("alice"));
        var html = RenderAgain(host, sp);

        Assert.Contains("AUTHED", html, StringComparison.Ordinal);
        Assert.DoesNotContain("SIGN IN", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_change_asks_the_resource_policy_again()
    {
        var provider = new SwitchableUser(Principal("alice"));
        var services = new ServiceCollection().AddSingleton<IUserProvider>(provider);
        WithOwnerPolicy(services);
        var sp = services.BuildServiceProvider();
        var product = new Product("alice");
        var host = new UserSwitchHost { Gate = () => Authorize(product, nameof(Product.Mark)).Authorized(_ => Span["MARK"]).Forbidden[Span["FORBIDDEN"]] };
        Assert.Contains("MARK", RenderAgain(host, sp), StringComparison.Ordinal);

        provider.Become(Principal("bob"));
        var html = RenderAgain(host, sp);

        Assert.Contains("FORBIDDEN", html, StringComparison.Ordinal);
        Assert.DoesNotContain("MARK", html, StringComparison.Ordinal);
    }

    // The policy provider is real; the authorization service is a synchronous evaluator, so the verdict lands within
    // the single test render frame. (The real DefaultAuthorizationService completes on a continuation; in a live
    // session that re-renders, but a one-shot RenderAsLiveRoot would only capture the pre-resolution frame.)
    private static void WithAdminsPolicy(IServiceCollection services)
    {
        services.AddAuthorizationCore(o => o.AddPolicy("admins-only", p => p.RequireRole("admin")));
        services.AddSingleton<IAuthorizationService>(new SyncAuthz());
    }

    private static void WithOwnerPolicy(IServiceCollection services)
    {
        services.AddAuthorizationCore(o => o.AddPolicy("owns-it", p => p.AddRequirements(new OwnsIt())));
        services.AddSingleton<IAuthorizationService>(new SyncAuthz());
    }

    private static void WithPendingPolicy(IServiceCollection services)
    {
        services.AddAuthorizationCore(o => o.AddPolicy("owns-it", p => p.AddRequirements(new OwnsIt())));
        services.AddSingleton<IAuthorizationService>(new PendingAuthz());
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
                    ? Authorize(Role.Admin).Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
                    : Editors
                        ? Authorize(Role.Admin, new Role("editor")).Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
                        : Authorize().Authorized(_ => Span["AUTHED"]).NotAuthorized(Span["DENIED"])
            ];
    }

    private sealed partial class UserSwitchHost : Component
    {
        internal Func<Component>? Gate;

        protected override Component? Render() => Div[Gate!()];
    }

    private sealed record Product(string Owner)
    {
        public void Mark()
        {
        }

        public void Delete()
        {
        }
    }

    private sealed class Supplier
    {
        public static void Create()
        {
        }
    }

    private sealed class OwnsIt : IAuthorizationRequirement;

    private static IUserProvider Anonymous() => new FixedUser(new ClaimsPrincipal(new ClaimsIdentity()));

    private static IUserProvider User(string name, params string[] roles) => new FixedUser(Principal(name, roles));

    private static ClaimsPrincipal Principal(string name, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name) };
        foreach (var r in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, r));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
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

    private sealed class SwitchableUser(ClaimsPrincipal principal) : IUserProvider
    {
        public ClaimsPrincipal Current { get; private set; } = principal;

        public event EventHandler? Changed;

        public void Become(ClaimsPrincipal next)
        {
            Current = next;
            Changed?.Invoke(this, EventArgs.Empty);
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

    // Synchronous requirement evaluator — faithful to RequireRole and the owner requirement, but completes inline.
    private sealed class SyncAuthz : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            foreach (var req in requirements)
            {
                var met = req switch
                {
                    RolesAuthorizationRequirement roles => roles.AllowedRoles.Any(user.IsInRole),
                    OwnsIt => resource is Product product && product.Owner == user.Identity?.Name,
                    _ => true,
                };
                if (!met)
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

    // An authorization service that never answers, so the gate stays on its Checking slot.
    private sealed class PendingAuthz : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            new TaskCompletionSource<AuthorizationResult>().Task;

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            throw new NotSupportedException();
    }
}
