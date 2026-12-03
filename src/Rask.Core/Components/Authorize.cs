using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     Shows its content to the user an <c>[Authorize]</c> rule admits, and one of three other slots otherwise — the
///     headless analogue of Blazor's <c>AuthorizeView</c>, with <b>no markup of its own</b> (transparent like
///     <see cref="Fragment" />):
///     <list type="bullet">
///         <item><c>Authorize()[…]</c> — anyone signed in.</item>
///         <item><c>Authorize(Roles.Admin)[…]</c> — a user in one of the comma-separated roles.</item>
///         <item>
///             <c>Authorize(product, nameof(Product.Mark))[…]</c> — whoever the aggregate's own write admits, its
///             <c>[Authorize]</c> asked of that product; <c>Authorize&lt;Supplier&gt;(nameof(Supplier.Create))[…]</c>
///             asks it of no instance. Hiding and refusing read one rule, so the button shows exactly when the write runs.
///         </item>
///     </list>
///     <para>
///         The outcomes are steps: the content (or <see cref="Authorized" />, handed the user) when the rule admits;
///         <see cref="NotSignedIn" /> for an anonymous visitor it refuses; <see cref="Forbidden" /> for a signed-in user it
///         refuses; <see cref="Checking" /> while the user provider is loading or a policy is being asked. An omitted
///         slot renders nothing; <see cref="NotAuthorized" /> answers both refusals where its own slot is not given.
///     </para>
///     <para>
///         Roles and the sign-in are answered in <see cref="Render" />, with no flicker. A policy — the rule's, or one
///         named with <see cref="Policy" /> — is asked through <c>IAuthorizationService</c> with the resource, in
///         <see cref="OnUpdated" /> and again whenever the user changes (<see cref="IUserProvider.Changed" />).
///     </para>
/// </summary>
public sealed class Authorize : Component
{
    // What a bare Authorize() asks: anyone signed in, as a bare [Authorize] does.
    private static readonly IAuthorizeData[] SignedIn = [new AuthorizeAttribute()];

    private IAuthorizeData[] _asked = SignedIn;
    private object? _resource;

    // The roles string _asked was built from, so a gate that names the same roles each render keeps its rule.
    private string? _roles;

    // The rule with Policy added, built once per (_asked, Policy).
    private IAuthorizeData[]? _withPolicy;
    private IAuthorizeData[]? _withPolicyOf;
    private string? _withPolicyName;

    // null = not asked yet (or nothing to ask); true/false once a policy answered. Read in Render.
    private bool? _policyAllowed;

    // Monotonic token: each policy evaluation captures it at entry; a slower one whose token is no longer current
    // must not overwrite a newer verdict (the principal changed mid-flight).
    private int _policyGen;
    private IUserProvider? _provider;
    private IServiceProvider? _services;

    // The outcomes' content, said by the chain's slots this render (NotSignedIn[…], Forbidden[…], Checking[…]).
    private Component? _notSignedIn;
    private Component? _forbidden;
    private Component? _checking;

    // The current principal from the resolved provider; never null.
    private ClaimsPrincipal CurrentUser =>
        _provider?.Current ?? new ClaimsPrincipal(new ClaimsIdentity());

    // Transparent — Authorize emits nothing itself, it only selects one slot.
    protected override string? TagName => null;

    /// <summary>
    ///     A named ASP.NET authorization policy asked on top of the rule (both must pass):
    ///     <c>Authorize().Policy("over-18")</c>. Needs <c>AddAuthorization()</c> (server) /
    ///     <c>AddAuthorizationCore()</c> (WASM).
    /// </summary>
    public string? Policy { get; set; }

    /// <summary>
    ///     Rendered when the rule admits, handed the current <see cref="ClaimsPrincipal" /> so the content can read the
    ///     user (a name) with no subscription of its own — it re-runs whenever the gate re-renders. When unset, the
    ///     content in the indexer is shown instead: <c>Authorize(Roles.Admin)[adminPanel]</c>.
    /// </summary>
    public Fn<ClaimsPrincipal, Component>? Authorized { get; set; }

    /// <summary>
    ///     What an anonymous visitor the rule refuses sees — a sign-in link, say: <c>Authorize(Roles.Admin)
    ///     .NotSignedIn[Ui.Link.Href("/login")["Sign in"]][adminPanel]</c>. Nothing by default.
    /// </summary>
    [SkipFactory]
    public AuthorizeSlot NotSignedIn => new(this, AuthorizeOutcome.NotSignedIn);

    /// <summary>
    ///     What a signed-in user the rule refuses sees: <c>Authorize(Roles.Admin).Forbidden[Ui.Text["Admins only."]][…]</c>.
    ///     Nothing by default.
    /// </summary>
    [SkipFactory]
    public AuthorizeSlot Forbidden => new(this, AuthorizeOutcome.Forbidden);

    /// <summary>
    ///     Rendered for either refusal whose own slot (<see cref="NotSignedIn" />, <see cref="Forbidden" />) is not given.
    ///     Defaults to nothing.
    /// </summary>
    public Component? NotAuthorized { get; set; }

    /// <summary>
    ///     What shows while the user provider is loading or a policy is being asked:
    ///     <c>Authorize(product, nameof(Product.Mark)).Checking[Ui.Skeleton][…]</c>. Nothing by default.
    /// </summary>
    [SkipFactory]
    public AuthorizeSlot Checking => new(this, AuthorizeOutcome.Checking);

    /// <summary>Fills one outcome's slot, for the render in hand; <see cref="AuthorizeSlot" />'s indexer calls it.</summary>
    internal Authorize Show(AuthorizeOutcome outcome, IReadOnlyCollection<Component?> content)
    {
        var shown = new Fragment { Children = [.. content] };
        switch (outcome)
        {
            case AuthorizeOutcome.NotSignedIn:
                _notSignedIn = shown;
                break;
            case AuthorizeOutcome.Forbidden:
                _forbidden = shown;
                break;
            default:
                _checking = shown;
                break;
        }

        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <summary>What the roles entry asks: one of <paramref name="roles" />, or, for none, anyone signed in.</summary>
    internal Authorize AskRoles(string? roles)
    {
        if (roles is null)
        {
            _roles = null;
            return Ask(SignedIn, resource: null);
        }

        if (!string.Equals(roles, _roles, StringComparison.Ordinal))
        {
            _roles = roles;
            return Ask([new AuthorizeAttribute { Roles = roles }], resource: null);
        }

        return Ask(_asked, resource: null);
    }

    /// <summary>What an operation entry asks: the write's own rule, of <paramref name="resource" />.</summary>
    internal Authorize AskOperation(IAuthorizeData[] rule, object? resource)
    {
        _roles = null;
        return Ask(rule, resource);
    }

    // The whole rule: what the entry asked, and Policy on top.
    private IAuthorizeData[] RuleNow()
    {
        if (string.IsNullOrEmpty(Policy))
        {
            return _asked;
        }

        if (!ReferenceEquals(_withPolicyOf, _asked) || !string.Equals(_withPolicyName, Policy, StringComparison.Ordinal))
        {
            _withPolicy = [.. _asked, new AuthorizeAttribute(Policy)];
            _withPolicyOf = _asked;
            _withPolicyName = Policy;
        }

        return _withPolicy!;
    }

    private Authorize Ask(IAuthorizeData[] rule, object? resource)
    {
        // Each render's chain says its slots again; one it no longer says shows nothing.
        (_notSignedIn, _forbidden, _checking) = (null, null, null);

        // A rule or a resource that moved is a new question: the last verdict answered another, so it is dropped, and
        // the gate counts as changed so OnUpdated asks again.
        if (!ReferenceEquals(rule, _asked) || !object.Equals(resource, _resource))
        {
            _asked = rule;
            _resource = resource;
            _policyAllowed = null;
            BuilderRuntime.MarkChanged(this);
        }

        return this;
    }

    protected override Task OnMount()
    {
        _services = LiveRenderContext.Current?.Services;
        _provider = _services?.GetService<IUserProvider>();
        if (_provider is not null)
        {
            _provider.Changed += OnUserChanged;
        }

        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        if (_provider is not null)
        {
            _provider.Changed -= OnUserChanged;
        }

        return Task.CompletedTask;
    }

    protected override async Task OnUpdated()
    {
        if (!AccessRule.AsksPolicy(RuleNow()))
        {
            _policyAllowed = null;
            return;
        }

        await AskPolicy(CurrentUser).ConfigureAwait(false);
    }

    protected override Component? Render()
    {
        var rule = RuleNow();
        if ((_provider?.IsLoading ?? false) || (AccessRule.AsksPolicy(rule) && _policyAllowed is null))
        {
            return _checking;
        }

        var user = CurrentUser;
        if (AccessRule.AdmitsNow(user, rule) && (!AccessRule.AsksPolicy(rule) || _policyAllowed == true))
        {
            // Runs fresh with the current principal on every re-render, so user-dependent markup stays in sync.
            return Authorized is { } authorized
                ? authorized.Invoke(user)
                : new Fragment { Children = Children ?? [] };
        }

        return user.Identity?.IsAuthenticated == true
            ? _forbidden ?? NotAuthorized
            : _notSignedIn ?? NotAuthorized;
    }

    // Re-render on sign-in/out. A policy's verdict answered the old principal, so it is dropped and asked again —
    // the Checking slot shows in between.
    private void OnUserChanged(object? sender, EventArgs e)
    {
        if (AccessRule.AsksPolicy(RuleNow()))
        {
            _policyAllowed = null;
            _ = AskPolicyThenRender();
            return;
        }

        StateHasChanged();
    }

    private async Task AskPolicyThenRender()
    {
#pragma warning disable S6966 // request the paint, never wait for the frame: nothing after this needs it sent
        StateHasChanged(); // paint the Checking slot now
        await AskPolicy(CurrentUser).ConfigureAwait(false);
        StateHasChanged(); // paint the verdict
#pragma warning restore S6966
    }

    // AccessRule is the one evaluation a write's [Authorize] gets too; it refuses on a policy that throws or on no
    // authorization services, so the gate never sticks on Checking.
    private async Task AskPolicy(ClaimsPrincipal principal)
    {
        // Captured synchronously, before any await: a newer evaluation bumps it, and this one then drops its verdict.
        var gen = ++_policyGen;
        var allowed = await AccessRule.Allows(principal, RuleNow(), _resource, _services).ConfigureAwait(false);
        if (gen == _policyGen)
        {
            _policyAllowed = allowed;
        }
    }
}
