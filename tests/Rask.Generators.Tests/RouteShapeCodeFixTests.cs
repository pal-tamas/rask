using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The route shapes that went, each with its quick-fix: a segment's constraint (RASK241), a name a segment or a query
///     key is read under anyway (RASK242, and a bare <c>[RouteParam]</c> — CS7036), and a route handed to <c>Go.To</c>
///     (RASK243).
/// </summary>
public class RouteShapeCodeFixTests
{
    [Theory]
    [InlineData("/drivers/{id:guid}", "/drivers/{id}")]
    [InlineData("/x/{id:int}/y/{slug:alpha?}", "/x/{id}/y/{slug?}")]
    public async Task The_RASK241_fix_drops_every_constraint_of_the_template(string template, string expected)
    {
        var source = $$"""
            using Rask.Core;
            using Rask.Core.Routing;
            namespace Demo;
            [Route("{{template}}")]
            public sealed class DriverPage : Component
            {
                public int Id { get; set; }
                public string? Slug { get; set; }
                public override Component? Render() => this;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyGeneratorFixAsync(new RoutesGenerator(), new RouteConstraintCodeFixProvider(), "RASK241", source);

        Assert.Contains($"[Route(\"{expected}\")]", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[QueryParam(\"dir\")] public string? Dir { get; set; }", "[QueryParam] public string? Dir { get; set; }")]
    [InlineData("[RouteParam(\"id\")] public int Id { get; set; }", "    public int Id { get; set; }")]
    public async Task The_RASK242_fix_drops_the_name_it_is_read_under_anyway(string declared, string expected)
    {
        var source = $$"""
            using Rask.Core;
            using Rask.Core.Routing;
            namespace Demo;
            [Route("/drivers/{id}")]
            public sealed class DriverPage : Component
            {
                {{declared}}
                public override Component? Render() => this;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyGeneratorFixAsync(new RoutesGenerator(), new RedundantRouteNameCodeFixProvider(), "RASK242", source);

        Assert.Contains(expected, fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Param(\"", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bare_RouteParam_is_taken_off_and_its_doc_comment_stays()
    {
        var source = """
            using Rask.Core;
            using Rask.Core.Routing;
            namespace Demo;
            [Route("/drivers/{Id}")]
            public sealed class DriverPage : Component
            {
                /// <summary>The driver shown.</summary>
                [RouteParam]
                public int Id { get; set; }
                public override Component? Render() => this;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyCompilerFixAsync(new RedundantRouteNameCodeFixProvider(), "CS7036", source);

        Assert.Contains("/// <summary>The driver shown.</summary>\n    public int Id { get; set; }", fixed_.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("RouteParam", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Go.To(Routes.DriversPage());", "Routes.DriversPage().Go();")]
    [InlineData("Go.To(Routes.DriversPage()).Replacing();", "Routes.DriversPage().Go().Replacing();")]
    [InlineData("Go.To(ok ? Routes.DriversPage() : Routes.HomePage());", "(ok ? Routes.DriversPage() : Routes.HomePage()).Go();")]
    public async Task The_RASK243_fix_goes_to_the_route_by_its_own_Go(string written, string expected)
    {
        var source = $$"""
            using Rask.Core;
            using Rask.Core.Routing;
            namespace Demo;
            public static class Routes
            {
                public static RouteUrl DriversPage() => new("/drivers");
                public static RouteUrl HomePage() => new("/");
            }
            public static class Moves
            {
                public static void Move(bool ok)
                {
                    {{written}}
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(new GoToRouteAnalyzer(), new GoToRouteCodeFixProvider(), "RASK243", source);

        Assert.Contains(expected, fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_raw_path_given_to_Go_To_is_no_RASK243()
    {
        var source = """
            using Rask.Core;
            namespace Demo;
            public static class Moves
            {
                public static void Move(string next) => Go.To(next);
            }
            """;

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new GoToRouteAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK243");
    }
}
