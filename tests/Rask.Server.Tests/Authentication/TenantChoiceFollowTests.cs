using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Rask.Data;
using Rask.Server.Authentication;

namespace Rask.Server.Tests.Authentication;

/// <summary>
///     With <c>TenantChoiceOptions.SignIn</c> set, what one page of a sign-in chose is remembered, and every open page
///     of the same sign-in acts in it at its next event: <c>Follow</c> swaps the <c>rask:tenant</c> claim on the
///     principal the session is about to act under.
/// </summary>
public sealed class TenantChoiceFollowTests
{
    private static readonly Guid Acme = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly Guid Globex = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff");

    [Fact]
    public async Task An_open_page_of_the_same_sign_in_follows_the_tenant_chosen_last()
    {
        var choice = Choice();
        var open = Admin("session-1", tenant: Acme);

        await ChooseAsync(choice, Admin("session-1"), Globex);
        var followed = choice.Follow(open, open);

        Assert.Equal(Globex.ToString(), Assert.IsType<ClaimsPrincipal>(followed).FindFirst(TenantInFlight.ClaimType)?.Value);
        Assert.Single(followed.FindAll(TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task A_page_of_another_sign_in_stays_where_it_is()
    {
        var choice = Choice();
        var open = Admin("session-2", tenant: Acme);

        await ChooseAsync(choice, Admin("session-1"), Globex);
        var followed = choice.Follow(open, open);

        Assert.Same(open, followed);
    }

    [Fact]
    public async Task Leaving_takes_the_chosen_tenant_off_every_open_page_of_the_sign_in()
    {
        var choice = Choice();
        var open = Admin("session-1", tenant: Acme);

        await ChooseAsync(choice, Admin("session-1"), tenant: null);
        var followed = choice.Follow(open, open);

        Assert.Null(Assert.IsType<ClaimsPrincipal>(followed).FindFirst(TenantInFlight.ClaimType));
    }

    [Fact]
    public void A_principal_a_revalidator_built_afresh_keeps_the_tenant_the_page_was_in()
    {
        var choice = Choice();
        var held = Admin("session-1", tenant: Acme);

        var followed = choice.Follow(held, Admin("session-1"));

        Assert.Equal(Acme.ToString(), followed?.FindFirst(TenantInFlight.ClaimType)?.Value);
    }

    [Fact]
    public void A_user_who_may_no_longer_choose_loses_the_chosen_tenant()
    {
        var choice = Choice();
        var held = Admin("session-1", tenant: Acme);

        var followed = choice.Follow(held, Member("session-1"));

        Assert.Null(followed?.FindFirst(TenantInFlight.ClaimType));
    }

    [Fact]
    public void A_tenant_the_app_s_own_sign_in_wrote_is_left_alone()
    {
        var choice = Choice();
        var own = Admin("session-1");
        ((ClaimsIdentity)own.Identity!).AddClaim(new Claim(TenantInFlight.ClaimType, Acme.ToString()));

        var followed = choice.Follow(own, own);

        Assert.Same(own, followed);
    }

    [Fact]
    public async Task Without_a_sign_in_named_nothing_is_followed()
    {
        var choice = Choice(signIn: false);
        var open = Admin("session-1", tenant: Acme);

        await ChooseAsync(choice, Admin("session-1"), Globex);
        var followed = choice.Follow(open, open);

        Assert.Same(open, followed);
    }

    private static TenantChoice<object> Choice(bool signIn = true)
    {
        var options = new TenantChoiceOptions();
        if (signIn)
        {
            options.Cookie(static user => user.FindFirst("sid")?.Value);
        }

        return new TenantChoice<object>(
            static (id, _) => Task.FromResult<object?>(id == Acme || id == Globex ? id : null),
            onChosen: signIn ? null : static (_, _) => Task.CompletedTask,
            options,
            signIn ? new TenantChoiceCookie(new EphemeralDataProtectionProvider()) : null,
            new TenantChoices());
    }

    private static async Task ChooseAsync(TenantChoice<object> choice, ClaimsPrincipal user, Guid? tenant)
    {
        var context = new DefaultHttpContext { User = user };

        var status = await choice.Choose(context, tenant?.ToString());

        Assert.Equal(StatusCodes.Status204NoContent, status);
    }

    private static ClaimsPrincipal Admin(string signIn, Guid? tenant = null)
    {
        var principal = Member(signIn);
        var identity = (ClaimsIdentity)principal.Identity!;
        identity.AddClaim(new Claim(ClaimTypes.Role, "admin"));
        return tenant is { } chosen ? ChosenTenantClaim.With(principal, chosen.ToString()) : principal;
    }

    private static ClaimsPrincipal Member(string signIn) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "ada"), new Claim("sid", signIn)], "AppSignIn"));
}
