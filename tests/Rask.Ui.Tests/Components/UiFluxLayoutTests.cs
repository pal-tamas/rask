namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     The layout pieces taken from Flux UI: the separator, the spacer, the sidebar and its toggle, the navigation
///     list, and the type scale.
/// </summary>
public partial class UiFluxLayoutTests
{
    // ---- spacer ---------------------------------------------------------------------------------

    [Fact]
    public void A_spacer_is_an_empty_div_that_grows_with_no_aria_as_Fluxs_is() =>
        Assert.Equal("<div class=\"flex-1\" data-ui-spacer=\"\"></div>", Ui.Spacer.ToHtml());

    // ---- main -----------------------------------------------------------------------------------

    // Whether the test's own flow is in an archived tenant: an async local, so a test beside it draws no banner.
    private static readonly AsyncLocal<bool> InArchivedTenant = new();

    [Fact]
    public void An_archived_tenants_main_says_it_is_read_only_above_the_page_and_another_tenants_none()
    {
        ArchivedTenant.IsCurrent = static () => InArchivedTenant.Value;

        InArchivedTenant.Value = true;
        var archived = Ui.Main.Inset(true)[P.Id("page")["Drivers list"]].ToHtml();
        InArchivedTenant.Value = false;
        var live = Ui.Main.Inset(true)[P.Id("page")["Drivers list"]].ToHtml();

        Assert.Contains("data-ui-archived-tenant", archived, StringComparison.Ordinal);
        Assert.Contains("Archived account — read only", archived, StringComparison.Ordinal);
        Assert.True(archived.IndexOf("data-ui-archived-tenant", StringComparison.Ordinal) < archived.IndexOf("Drivers list", StringComparison.Ordinal));
        Assert.DoesNotContain("data-ui-archived-tenant", live, StringComparison.Ordinal);
        Assert.Contains("Drivers list", live, StringComparison.Ordinal);
    }

    // ---- type -----------------------------------------------------------------------------------

    [Fact]
    public void A_card_heading_takes_a_heading_level()
    {
        Assert.Contains("<div", Ui.CardHeading["Total"].ToHtml());
        Assert.Contains("<h3", Ui.CardHeading.Level(3)["Total"].ToHtml());
    }
}
