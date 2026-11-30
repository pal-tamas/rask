using System.Security.Claims;

namespace Rask.Data.Tests;

/// <summary>
/// <c>Current.MayChooseTenant</c> answers whether the signed-in user may choose a tenant to act in, by the rules the
/// host's tenant choice keeps — what decides whether a page shows its tenant picker.
/// </summary>
public sealed class CurrentMayChooseTenantTests
{
    [Fact]
    public void A_user_the_rules_allow_may_choose()
    {
        var admin = SignedIn("admin");

        bool mayChoose;
        using (Db.UseScope(new SessionScope(admin, new Rules(user => user.IsInRole("admin")))))
        {
            mayChoose = Current.MayChooseTenant;
        }

        Assert.True(mayChoose);
    }

    [Fact]
    public void A_user_the_rules_refuse_may_not_choose()
    {
        var member = SignedIn("member");

        bool mayChoose;
        using (Db.UseScope(new SessionScope(member, new Rules(user => user.IsInRole("admin")))))
        {
            mayChoose = Current.MayChooseTenant;
        }

        Assert.False(mayChoose);
    }

    [Fact]
    public void Nobody_signed_in_may_not_choose_whatever_the_rules_say()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        bool mayChoose;
        using (Db.UseScope(new SessionScope(anonymous, new Rules(_ => true))))
        {
            mayChoose = Current.MayChooseTenant;
        }

        Assert.False(mayChoose);
    }

    [Fact]
    public void An_app_that_maps_no_tenant_choice_lets_nobody_choose()
    {
        var admin = SignedIn("admin");

        bool mayChoose;
        using (Db.UseScope(new SessionScope(admin, rules: null)))
        {
            mayChoose = Current.MayChooseTenant;
        }

        Assert.False(mayChoose);
        Assert.False(Current.MayChooseTenant);
    }

    private static ClaimsPrincipal SignedIn(string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private sealed class Rules(Func<ClaimsPrincipal, bool> mayChoose) : ITenantChoiceRules
    {
        public bool MayChoose(ClaimsPrincipal principal) => mayChoose(principal);
    }

    // What a session or request holds: its principal, and the host's tenant choice rules.
    private sealed class SessionScope(ClaimsPrincipal principal, ITenantChoiceRules? rules) : IServiceProvider, IPrincipalSource
    {
        public ClaimsPrincipal? Current => principal;

        public object? GetService(Type serviceType) =>
            serviceType == typeof(IPrincipalSource) ? this
            : serviceType == typeof(ITenantChoiceRules) ? rules
            : null;
    }
}
