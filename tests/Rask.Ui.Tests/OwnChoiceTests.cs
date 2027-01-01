using System.ComponentModel.DataAnnotations;
using Rask.Testing;

namespace UiTests;

/// <summary>A choice nobody asks about is the browser's: it has a default, a form reads it by its name, and the page is sent nothing. One that is asked about is sent.</summary>
public sealed partial class OwnChoiceTests : ComponentTest
{
    private const string Sent = "data-rask-on-";

    private string? _heard;

    [Fact]
    public void A_select_nobody_listens_to_says_its_default_and_sends_nothing()
    {
        var page = Render(() => Ui.Select.Value("eur").Name("currency")[Ui.SelectTrigger[Ui.SelectValue], Ui.SelectContent[Ui.SelectItem.Value("usd")["Dollar"], Ui.SelectItem.Value("eur")["Euro"], Ui.SelectItem.Value("gbp").Disabled()["Pound"]]]);

        Assert.DoesNotContain(Sent, page.Html, StringComparison.Ordinal);
        Assert.Equal("eur", page.Find("[data-rask-list-own]").Attribute("data-rask-list-own"));
        Assert.Equal(["usd", "eur", "gbp"], page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-value")));
        Assert.Equal(["false", "true", "false"], page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("aria-selected")));
        Assert.Equal(("currency", "eur"), (page.Find("input").Attribute("name"), page.Find("input").Attribute("value")));
        Assert.Contains("Euro", page.Find("[role=\"combobox\"]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void One_with_nothing_chosen_yet_posts_an_empty_word()
    {
        var page = Render(() => Ui.Select.Name("size").Placeholder("Pick a size")[Ui.SelectTrigger[Ui.SelectValue], Ui.SelectContent[Ui.SelectItem["Small"], Ui.SelectItem["Large"]]]);

        Assert.DoesNotContain(Sent, page.Html, StringComparison.Ordinal);
        Assert.Equal("", page.Find("[data-rask-list-own]").Attribute("data-rask-list-own"));
        Assert.Equal("", page.Find("input").Attribute("value") ?? "");
    }

    [Fact]
    public void A_select_that_is_asked_about_is_sent_its_pick()
    {
        var page = Render(() => Ui.Select.Value("usd").OnChange(value => _heard = value)[Ui.SelectTrigger[Ui.SelectValue], Ui.SelectContent[Ui.SelectItem.Value("usd")["Dollar"], Ui.SelectItem.Value("eur")["Euro"]]]);

        Assert.Equal(2, page.FindAll("[role=\"option\"][data-rask-on-click]").Count);
        Assert.Empty(page.FindAll("[data-rask-list-own]"));
    }

    [Fact]
    public void A_radio_group_a_checkbox_and_a_switch_nobody_listens_to_send_nothing_and_keep_their_defaults()
    {
        var page = Render(() => Div[
            Ui.RadioGroup.Value("b").Id("plan")[Ui.RadioGroupItem.Value("a"), Ui.RadioGroupItem.Value("b")],
            Ui.Checkbox.Checked().Name("news"),
            Ui.Switch.Checked().Name("night")]);

        Assert.DoesNotContain(Sent, page.Html, StringComparison.Ordinal);
        Assert.Equal([false, true, true, true], page.FindAll("input").Select(static box => box.Attributes.ContainsKey("checked")));
    }

    [Fact]
    public async Task A_radio_group_that_is_asked_about_is_sent_what_is_chosen()
    {
        var page = Render(() => Ui.RadioGroup.Value("a").OnChange(value => _heard = value)[Ui.RadioGroupItem.Value("a").Id("first"), Ui.RadioGroupItem.Value("b").Id("second")]);

        await page.On("#second").Change("b");

        Assert.Equal("b", _heard);
    }
}
