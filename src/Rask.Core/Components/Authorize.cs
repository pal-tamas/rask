using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     Who may do what. <c>[Authorize]</c> stands on the page, on the aggregate and on the method, and is asked wherever that is reached;
///     this component shows a part of a page only to whom it admits.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>On</term><description>What a user it refuses meets</description></listheader>
///         <item><term>a page</term><description>the sign-in page, or "you do not have permission" when signed in already</description></item>
///         <item><term>an aggregate</term><description>every write is refused, whoever calls it</description></item>
///         <item><term>one method of it</term><description>that write alone, in the aggregate's place</description></item>
///         <item><term>a component's method</term><description>the event does not run, and a message says so</description></item>
///     </list>
///     <para>
///         <c>[Authorize]</c> alone asks for a signed-in user, <c>Roles = "admin,office"</c> for one of these roles, <c>Policy</c> for
///         ASP.NET's policy of that name. <c>[Guest]</c> on a page sends on whoever is signed in already.
///     </para>
///     <para><b>Showing a part</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>Shown to</description></listheader>
///         <item><term><c>Authorize()[…]</c></term><description>anyone signed in</description></item>
///         <item><term><c>Authorize(Role.Admin)[…]</c></term><description>that role</description></item>
///         <item><term><c>Authorize&lt;Product>(nameof(Product.Create))[…]</c></term><description>whoever that write admits, so that button and rule cannot disagree</description></item>
///         <item><term><c>.NotSignedIn[…]</c>, <c>.Forbidden[…]</c></term><description>the others: signed out, or signed in and refused</description></item>
///     </list>
///     <para>
///         The rule of a write is asked first, also by its dry run and by a form over it: whoever may not run it sees the form disabled and
///         learns nothing of the values, such as a name that is taken. A test of such a form signs in somebody who may run the write.
///     </para>
///     <para>
///         Several <c>[Authorize]</c> on one write must all be met. Work with nobody signed in, such as a schedule, is refused a write that asks for a
///         role: run it with <c>Current.UsePrincipal(…)</c>, or open that write with <c>[AllowAnonymous]</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Only hiding the button. What is not shown can still be called. Put the attribute on the write and take the button's rule from
///         it, as above.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.AspNetCore.Authorization;
///
/// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
///
/// [Authorize(Roles = "admin")]
/// public sealed partial class Product : Aggregate<ProductId>
/// {
///     public ProductName Name { get; private set; }
///
///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
/// }
///
/// [Route("/stock"), Authorize]
/// public sealed partial class StockPage : Component
/// {
///     protected override Component? Render() =>
///     [
///         H1["Stock"],
///         Authorize<Product>(nameof(Product.Create))[A.Href("/products/new")["New product"]],
///         Authorize(Role.Admin).Forbidden[P["Ask an administrator for a new product."]]
///     ];
/// }
///     ]]></code>
/// </example>
/// <page address="authorization" title="Who may do what" group="Auth" order="2" description="Say who may open a page, call a write or run an event with one attribute, and show a part of the page only to whom that same rule admits." steps="none" search="Authorization in .NET: roles on pages and on writes" />
public sealed class Authorize : Component, ICarriesHandSteps
{
    // What a bare Authorize() asks: anyone signed in, as a bare [Authorize] does.
    private static readonly IAuthorizeData[] SignedIn = [new AuthorizeAttribute()];

    private static readonly IAuthorizeData[] Unsaid = [new AuthorizeAttribute()];

    // Null until the chain has said it, and a gate that was told nothing is shut: "anyone signed in" is an answer only Authorize() gives.
    private IAuthorizeData[]? _asked;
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

        return Ask(_asked!, resource: null);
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
        if (_asked is null)
        {
            return Unsaid;
        }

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

    // A row's key keeps another gate, or makes a new one: it asks what this one was told, and shows what it was told to.
    void ICarriesHandSteps.CarryTo(Component kept)
    {
        if (kept is not Authorize gate || _asked is null)
        {
            return;
        }

        gate._roles = _roles;
        gate.Ask(_asked, _resource);
        (gate._notSignedIn, gate._forbidden, gate._checking) = (_notSignedIn, _forbidden, _checking);
        BuilderRuntime.MarkChanged(gate);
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
        if (_asked is null)
        {
            return HostMode.IsDevelopmentInScope
                ? throw new InvalidOperationException("An Authorize gate has no rule, so it shows nothing. Open it by Authorize(), Authorize(Role.Admin) or Authorize(product, nameof(Product.Mark)), never by new.")
                : null;
        }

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
        StateHasChanged(); // paint the Checking slot now
        await AskPolicy(CurrentUser).ConfigureAwait(false);
        StateHasChanged(); // paint the verdict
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
