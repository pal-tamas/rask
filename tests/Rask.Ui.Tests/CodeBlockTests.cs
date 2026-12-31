using Rask.Testing;

namespace UiTests;

public sealed partial class CodeBlockTests : ComponentTest
{
    [Fact]
    public void Words_with_numbers_beside_them_are_cut_into_lines_and_words_alone_are_not()
    {
        var page = Render(static () => Fragment[Ui.CodeBlockContent.LineNumbers().Id("lines")["one\n\nthree\n"], Ui.CodeBlockContent.Id("words")["one\ntwo"]]);

        Assert.Equal(["one", "\n", "three"], page.FindAll("#lines [data-slot=\"code-block-line-content\"]").Select(static line => line.TextContent));
        Assert.Empty(page.FindAll("#words [data-slot=\"code-block-line\"]"));
        Assert.Equal("one\ntwo", page.Find("#words code").TextContent);
    }

    [Fact]
    public void Code_reads_from_left_to_right_takes_the_keyboard_and_counts_from_the_line_it_is_told()
    {
        var page = Render(static () => Ui.CodeBlockContent.LineNumbers().StartLine(995).Style("color:red")["a"]);

        var code = page.Find("pre");

        Assert.Equal(("ltr", "0", "true"), (code.Attribute("dir"), code.Attribute("tabindex"), code.Attribute("data-numbered")));
        Assert.Equal("counter-reset:line 994;color:red", code.Attribute("style"));
    }

    [Fact]
    public void The_button_that_copies_holds_its_text_and_asks_nothing_of_the_page()
    {
        var page = Render(static () => Ui.CodeBlockCopyButton.Value("npm \"ci\"").Class("mine"));

        var button = page.Find("button");

        Assert.Equal(("npm \"ci\"", "", "Copied", "Copy"), (button.Attribute("value"), button.Attribute("data-rask-copy"), button.Attribute("data-rask-copied"), button.Attribute("aria-label")));
        Assert.EndsWith("mine", button.Attribute("class"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_of_a_trace_stands_in_a_button_that_shows_the_rest()
    {
        var page = Render(static () => Ui.TraceCollapsible[
            Ui.TraceCollapsibleTrigger[Ui.TraceLine.Status(Ui.TraceLineStatus.Error)[Ui.TraceTitle["Failed"]]],
            Ui.TraceCollapsibleContent.Class("mine")["why"]
        ]);

        var (button, rest) = (page.Find("button[data-slot=\"trace-collapsible-trigger\"]"), page.Find("[data-slot=\"trace-collapsible-content\"]"));

        Assert.Equal(("false", rest.Attribute("id")), (button.Attribute("aria-expanded"), button.Attribute("aria-controls")));
        Assert.NotNull(rest.Attribute("hidden"));
        Assert.Equal("error", page.Find("button [data-slot=\"trace-line\"]").Attribute("data-status"));
        Assert.Contains("mine", page.Find("[data-slot=\"trace-collapsible-content-inner\"]").Attribute("class"), StringComparison.Ordinal);
    }
}
