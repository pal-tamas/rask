using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Rask.Core.Authorization;

namespace Rask.Core.Tests.Authorization;

// `await user.IsAuthorized(…)` asks the same rule the Authorize gate and the aggregate's own write ask: roles, or the
// write's [Authorize] by its name (OperationRules, seeded here as the generator seeds it at start-up).
public class PrincipalAccessTests
{
    public PrincipalAccessTests() =>
        OperationRules.Declare(typeof(Invoice), new Dictionary<string, IAuthorizeData[]>
        {
            ["Approve"] = [new AuthorizeAttribute { Roles = "approver" }],
            ["Read"] = [],
        });

    [Fact]
    public async Task A_user_in_one_of_the_roles_is_authorized()
    {
        var user = Principal("ana", "editor");

        var authorized = await user.IsAuthorized("admin,editor");

        Assert.True(authorized);
    }

    [Fact]
    public async Task A_user_outside_the_roles_is_not_authorized()
    {
        var user = Principal("ana", "clerk");

        var authorized = await user.IsAuthorized("admin,editor");

        Assert.False(authorized);
    }

    [Fact]
    public async Task An_anonymous_visitor_is_not_in_any_role()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")]));

        var authorized = await user.IsAuthorized("admin");

        Assert.False(authorized);
    }

    [Fact]
    public async Task An_operation_asks_the_roles_its_write_names()
    {
        var approver = Principal("ana", "approver");
        var clerk = Principal("bo", "clerk");

        var approverMay = await approver.IsAuthorized<Invoice>(nameof(Invoice.Approve));
        var clerkMay = await clerk.IsAuthorized(new Invoice(), nameof(Invoice.Approve));

        Assert.True(approverMay);
        Assert.False(clerkMay);
    }

    [Fact]
    public async Task An_operation_whose_write_asks_nothing_admits_an_anonymous_visitor()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        var authorized = await anonymous.IsAuthorized(new Invoice(), "Read");

        Assert.True(authorized);
    }

    [Fact]
    public async Task An_unknown_operation_is_refused_with_the_writes_the_aggregate_has()
    {
        var user = Principal("ana", "approver");

        var error = await Assert.ThrowsAsync<ArgumentException>(() => user.IsAuthorized<Invoice>("Pay"));

        Assert.Contains("Approve", error.Message, StringComparison.Ordinal);
    }

    private static ClaimsPrincipal Principal(string name, params string[] roles) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, name), .. roles.Select(static role => new Claim(ClaimTypes.Role, role))], "test"));

    private sealed class Invoice
    {
        public static void Approve()
        {
        }
    }
}
