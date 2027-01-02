namespace Rask.OldTests;

/// <summary>
///     A toast never blocks a click on the page: the region takes no pointer event, only a toast does, and a long toast is
///     capped in height and scrolls inside itself (a short one keeps Flux's <c>overflow: visible</c>, #1260). Read from
///     the COMPILED sheet; the browser proof is the Server.E2E <c>TallToastClicksTests</c>.
/// </summary>
public sealed class UiToastClicksTests
{
    [Fact]
    public void The_toast_region_takes_no_pointer_event()
    {
        var body = Body(["[data-ui-toast]", "[data-ui-toast-group]"], "pointer-events:none");

        Assert.Contains("pointer-events:none", body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_toast_takes_pointer_events_and_keeps_Fluxs_overflow()
    {
        var body = Body(["[data-ui-toast-dialog]"], "pointer-events:auto");

        Assert.DoesNotContain("overflow", body, StringComparison.Ordinal);
        Assert.DoesNotContain("max-height", body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_toast_is_capped_in_height_and_scrolls_inside_itself()
    {
        var body = Body(["[data-ui-toast-dialog]", "[data-ui-toast-long]"], "overflow-y:auto");

        Assert.Contains("max-height:min(", body, StringComparison.Ordinal);
    }

    // The body of the rule whose selector names every part and sets the declaration.
    private static string Body(string[] parts, string declaration)
    {
        var bodies = UiStylesheetTests.Rules(UiStylesheet.Css)
            .Where(r => parts.All(p => r.Selector.Contains(p, StringComparison.Ordinal)))
            .Select(r => r.Body.Replace(" ", "", StringComparison.Ordinal))
            .Where(b => b.Contains(declaration, StringComparison.Ordinal))
            .ToList();

        Assert.True(bodies.Count > 0, $"No rule for {string.Join(", ", parts)} sets {declaration}.");
        return string.Concat(bodies);
    }
}
