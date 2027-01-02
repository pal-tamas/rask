using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Rask.Core.Routing;
using Rask.Testing;

namespace Rask.Dashboard.Tests;

using static Rask.Markup;

/// <summary>The document the console writes for itself: it is mounted in somebody else's app and takes nothing of theirs.</summary>
public sealed partial class DashboardDocumentTests : ComponentTest
{
    /// <summary>
    ///     Dark is a <c>dark</c> class on <c>&lt;html&gt;</c> from the operator's preference, never a
    ///     pinned theme.
    /// </summary>
    [Fact]
    public async Task The_document_is_dark_as_the_operator_has_it_and_pins_no_theme()
    {
        // Development, because the fail-closed default denies everyone in Production and the layout that carries
        // the head sits behind that policy.
        await using var h = new DashboardHarness(Batteries.None, environment: Environments.Development);
        h.Get<RouteState>().Path = "/_rask/system";

        var page = Rendered.RenderDocument(RaskDashboardShell, h.Services).Html;

        var root = Regex.Match(page, "<html[^>]*>").Value;

        Assert.StartsWith("<html", root, StringComparison.Ordinal);
        Assert.DoesNotContain("data-theme", root, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"data-rask-ui(?!-)", root);
        Assert.Contains("classList.toggle('dark'", page, StringComparison.Ordinal);
    }
}
