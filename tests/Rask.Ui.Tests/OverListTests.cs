using Rask.Testing;

namespace UiTests;

/// <summary>A list that says where it stands.</summary>
[Route("/crew")]
public sealed partial class CrewPage(RouteState route) : Component
{
    protected override Component? Render() =>
        Main[P.Id("at")[route.Path + "?" + string.Join('&', route.Query.OrderBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + "=" + q.Value))]];
}

/// <summary>A window over the list, with nothing said of how it closes.</summary>
[Route("/crew/create"), Over<CrewPage>]
public sealed partial class CrewCreate : Component
{
    protected override Component? Render() =>
        [Ui.Sheet.Id("window")[Ui.SheetHeader[Ui.SheetTitle["New"]]], Ui.AlertDialog.Id("sure").Open(true)[Ui.AlertDialogTitle["Sure?"]]];
}

/// <summary>A window over the list that says itself where closing goes.</summary>
[Route("/crew/own"), Over<CrewPage>]
public sealed partial class CrewOwn : Component
{
    private bool _heard;

    protected override Component? Render() => [Ui.Dialog.OnClose(() => _heard = true)[Ui.DialogTitle["New"]], P.Id("heard")[_heard ? "heard" : "nothing"]];
}

/// <summary>A page of its own, with a way back to the list.</summary>
[Route("/crew-reports")]
public sealed partial class CrewReports : Component
{
    protected override Component? Render() => Ui.Button.Id("back").Href(Routes.CrewPage().AsLeft())["Back"];
}

public sealed partial class OverListTests : ComponentTest
{
    [Fact]
    public async Task A_sheet_over_a_list_closes_back_to_it_with_its_filters_and_its_page()
    {
        var page = Rendered.Visit("/crew/create?page=3&q=ada");

        await page.On("#window").Raise("close");

        Assert.Equal("/crew?page=3&q=ada", page.TextOf("#at"));
        Assert.False(page.Exists("dialog"));
    }

    [Fact]
    public async Task A_dialog_that_says_what_closing_does_stays_the_pages()
    {
        var page = Rendered.Visit("/crew/own?page=3");

        await page.On("dialog").Raise("close");

        Assert.Equal("heard", page.TextOf("#heard"));
    }

    [Fact]
    public void A_question_beside_the_window_hears_nothing_of_its_closing()
    {
        var page = Rendered.Visit("/crew/create");

        Assert.False(page.Find("#sure").Attributes.ContainsKey("data-rask-on-close"));
        Assert.True(page.Find("#window").Attributes.ContainsKey("data-rask-on-close"));
    }

    [Fact]
    public void A_list_the_session_has_not_shown_is_the_route_as_given()
    {
        var page = Rendered.Visit("/crew-reports");

        Assert.Equal("/crew", page.Find("#back").Attribute("href"));
    }
}
