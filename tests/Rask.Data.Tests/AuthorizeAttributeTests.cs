using Harbour.Ambiguity;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

// `[Authorize]` as an app writes it: one attribute that sits on a class, a method and a property, which ASP.NET reads as
// its own through IAuthorizeData.
public sealed class AuthorizeAttributeTests
{
    [Fact]
    public void The_plain_Authorize_beside_ASP_NETs_using_is_Rask_Datas_on_every_target()
    {
        var carried = NoAmbiguityProbe.Carried();

        Assert.Equal(3, carried.Count);
        Assert.All(carried, static type => Assert.Same(typeof(Rask.Data.AuthorizeAttribute), type));
    }

    [Fact]
    public void It_is_authorize_data_ASP_NET_reads()
    {
        var data = new Rask.Data.AuthorizeAttribute("Curators") { Roles = "Purser", AuthenticationSchemes = "Bearer" };

        IAuthorizeData asked = data;

        Assert.Equal(("Curators", "Purser", "Bearer"), (asked.Policy, asked.Roles, asked.AuthenticationSchemes));
    }
}
