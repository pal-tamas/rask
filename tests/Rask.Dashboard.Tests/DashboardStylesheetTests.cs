using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Rask.Core.Routing;
using Rask.Dashboard.Pages;
using Rask.Testing;

namespace Rask.Dashboard.Tests;

using static Rask.Markup;

// Asserts on what the console SHIPS and what its document carries, not on the build that produced it. The
// console has ONE stylesheet: its own, compiled by its own Tailwind build with the kit taken in as Tailwind
// source (Styles/dashboard.css), embedded and inlined by DashboardLayout.
public sealed partial class DashboardStylesheetTests : ComponentTest
{
    [Fact]
    public void The_console_ships_one_stylesheet_of_its_own()
    {
        var sheets = typeof(DashboardLayout).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".css", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(["Rask.Dashboard.dashboard.css"], sheets);

        // Empty is DashboardStylesheet's documented behaviour when the resource is missing, and it would
        // render every page as unstyled HTML with nothing reporting it.
        Assert.NotEmpty(DashboardStylesheet.Css);
    }

    [Theory]
    [InlineData(".ui-sidebar-menu-button")] // a part of the kit's
    [InlineData(".md\\:table-cell")] // a class only the console's pages write
    [InlineData(".text-destructive")]
    public void The_consoles_sheet_has_the_kits_look_and_the_classes_its_pages_write(string rule) =>
        Assert.Contains(rule, DashboardStylesheet.Css, StringComparison.Ordinal);

    [Fact]
    public async Task The_document_inlines_the_consoles_sheet_and_nothing_else()
    {
        // Development, because the fail-closed default denies everyone in Production and the chrome under
        // test sits behind that policy.
        await using var h = new DashboardHarness(environment: Environments.Development);
        h.Get<RouteState>().Path = "/_rask";

        var html = Rendered.RenderDocument(RaskDashboardShell, h.Services).Html;

        Assert.Single(Regex.Matches(html, "<style[\\s>]"));
        Assert.Contains(DashboardStylesheet.Css, html, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"stylesheet\"", html, StringComparison.Ordinal);
    }

    // Every class with a rule of its own: `.name` in a selector.
    private static HashSet<string> Classes(string css) =>
        Regex.Matches(css, @"(?<![\w\\-])\.((?:\\.|[A-Za-z0-9_-])+)(?=[^{};]*\{)")
            .Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"))
            .Where(name => !char.IsDigit(name[0]))
            .ToHashSet(StringComparer.Ordinal);
}
