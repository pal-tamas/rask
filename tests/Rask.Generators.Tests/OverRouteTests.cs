using Microsoft.CodeAnalysis;

namespace Rask.Generators.Tests;

/// <summary>
///     A page over a list (<c>[Over&lt;CompaniesPage&gt;]</c>) is registered under the list, its template the part after
///     the list's, and its <c>Routes.X()</c> writes the whole address; an address outside the list's is RASK268.
/// </summary>
public class OverRouteTests
{
    private const string Pages = """
                                 using Rask.Core;
                                 using Rask.Core.Routing;
                                 namespace Demo;
                                 [Route("/")]
                                 public sealed partial class Layout : Component { }
                                 [Route("companies"), ParentRoute(typeof(Layout))]
                                 public sealed partial class CompaniesPage : Component { }
                                 [Route("/companies/create"), Over<CompaniesPage>]
                                 public sealed partial class CompanyCreate : Component { }
                                 [Route("/companies/{Id}/update"), Over<CompaniesPage>]
                                 public sealed partial class CompanyUpdate : Component
                                 {
                                     public int Id { get; set; }
                                 }
                                 """;

    [Fact]
    public void A_page_over_a_list_is_registered_under_it_by_the_part_of_its_address_after_the_lists()
    {
        var run = GeneratorDriverFixture.RunRoutes(Pages);

        var registry = run.GeneratedSource("__RaskRoutesRegistry.g.cs");

        Assert.DoesNotContain(run.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("new(typeof(global::Demo.CompanyCreate), \"create\", typeof(global::Demo.CompaniesPage)),", registry, StringComparison.Ordinal);
        Assert.Contains("new(typeof(global::Demo.CompanyUpdate), \"{Id}/update\", typeof(global::Demo.CompaniesPage)),", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void Its_route_helper_writes_the_whole_address()
    {
        var run = GeneratorDriverFixture.RunRoutes(Pages);

        var routes = run.GeneratedSource("Routes.g.cs");

        Assert.Contains("public static global::Rask.Core.Routing.RouteUrl CompanyCreate()", routes, StringComparison.Ordinal);
        Assert.Contains("public static global::Rask.Core.Routing.RouteUrl CompanyUpdate(int Id)", routes, StringComparison.Ordinal);
        Assert.Contains("\"/companies/create\"", routes, StringComparison.Ordinal);
    }

    [Fact]
    public void An_address_outside_the_lists_is_refused()
    {
        var run = GeneratorDriverFixture.RunRoutes(Pages.Replace("[Route(\"/companies/create\")", "[Route(\"/create\")", StringComparison.Ordinal));

        var refused = Assert.Single(run.Diagnostics, d => d.Id == "RASK268");

        Assert.Equal(DiagnosticSeverity.Error, refused.Severity);
        Assert.Contains("'/create'", refused.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
