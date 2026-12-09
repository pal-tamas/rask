using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>What the page guard asks (<c>RequireTenant</c>): whether the reader has a tenant now.</summary>
public sealed class TenantPresenceTests
{
    private static readonly Guid Acme = new("3f1c2a44-5d6e-4b7a-8c9d-0000000000a1");

    [Fact]
    public void A_reader_whose_claim_names_a_tenant_has_one_and_an_administrator_with_none_has_none()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var presence = new TenantPresence();

        var member = presence.IsIn(services, Reader(new Claim(TenantInFlight.ClaimType, Acme.ToString())));
        var admin = presence.IsIn(services, Reader());

        Assert.Equal((true, false), (member, admin));
    }

    [Fact]
    public void A_tenant_opened_with_Use_is_one()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var presence = new TenantPresence();

        bool inside;
        using (TenantInFlight.Use(Acme))
        {
            inside = presence.IsIn(services, Reader());
        }

        Assert.True(inside);
    }

    private static ClaimsPrincipal Reader(params Claim[] claims) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "someone"), .. claims], "Test"));
}
