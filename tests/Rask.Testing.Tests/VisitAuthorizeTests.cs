using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Routing;

namespace Rask.Testing.Tests;

[Route("/visit-tests/orders/{Id}")]
[Authorize]
public sealed partial class VisitOrderPage : Component
{
    public required int Id { get; init; }

    protected override Component? Render() => H1[$"Order {Id}"];
}

[Route("/visit-tests/audit")]
[Authorize(Roles = "admin")]
public sealed partial class VisitAuditPage : Component
{
    protected override Component? Render() => H1["Audit"];
}

// A page behind [Authorize] with a required init-only path parameter is opened by its address, over the test's own
// services: the route guard applies ASP.NET's default policies, so the test hands in only who is signed in.
public sealed class VisitAuthorizeTests
{
    [Fact]
    public void A_signed_in_reader_sees_a_guarded_page_filled_from_its_address()
    {
        var services = TestServiceProvider.With<IUserProvider>(new SignedIn());

        var page = Rendered.Visit("/visit-tests/orders/42", services);

        page.Shows("Order 42");
        page.IsAt("/visit-tests/orders/42");
    }

    [Fact]
    public void A_reader_nobody_signed_in_is_sent_to_sign_in()
    {
        var services = TestServiceProvider.With<IUserProvider>(new AnonymousUserProvider());

        var page = Rendered.Visit("/visit-tests/orders/42", services);

        page.IsAt("/login");
        page.DoesNotShow("Order 42");
    }

    [Fact]
    public void A_reader_nobody_signed_in_is_sent_to_the_sign_in_page_the_app_names()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IUserProvider, AnonymousUserProvider>()
            .AddSingleton(new SignInPage("/signin"))
            .BuildServiceProvider();

        var page = Rendered.Visit("/visit-tests/orders/42", services);

        page.IsAt("/signin?returnUrl=/visit-tests/orders/42");
    }

    [Fact]
    public void A_role_the_reader_lacks_keeps_them_out()
    {
        var services = TestServiceProvider.With<IUserProvider>(new SignedIn());

        var page = Rendered.Visit("/visit-tests/audit", services);

        page.DoesNotShow("Audit");
    }

    private sealed class SignedIn : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ada")], "test"));

        public event EventHandler? Changed
        {
            add
            {
                // The reader stays signed in for the whole test, so there is nothing to subscribe to.
            }

            remove
            {
                // Nothing was subscribed.
            }
        }
    }
}
