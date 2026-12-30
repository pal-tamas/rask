using Rask.Testing;

namespace UiTests;

public sealed partial class CommandTests : ComponentTest
{
    [Fact]
    public async Task A_command_runs_when_pressed_and_one_that_is_off_has_nothing_to_run()
    {
        List<string> run = [];
        var page = Render(() => Ui.Command[
            Ui.CommandInput.Placeholder("Search"),
            Ui.CommandList[
                Ui.CommandGroup.Heading("Things")[
                    Ui.CommandItem.Id("on").OnClick(() => run.Add("on"))["Open", Ui.CommandShortcut["⌘O"]],
                    Ui.CommandItem.Id("off").Disabled().OnClick(() => run.Add("off"))["Shut"]]]]);

        await page.On("#on").Click();

        Assert.Equal(["on"], run);
        Assert.Null(page.Find("#off").Attribute("data-rask-on-click"));
        Assert.Equal("true", page.Find("#off").Attribute("aria-disabled"));
        Assert.Contains("Open", page.Find("#on").Attribute("data-rask-match"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_input_and_the_groups_are_tied_to_what_they_name()
    {
        var page = Render(() => Ui.Command[Ui.CommandInput, Ui.CommandList[Ui.CommandGroup.Heading("Things")[Ui.CommandItem["Open"]]]]);

        Assert.Equal(page.Find("[role=\"listbox\"]").Attribute("id"), page.Find("[role=\"combobox\"]").Attribute("aria-controls"));
        Assert.Equal(page.Find("[cmdk-group-heading]").Attribute("id"), page.Find("[role=\"group\"][aria-labelledby]").Attribute("aria-labelledby"));
    }

    [Fact]
    public void In_a_dialog_the_input_takes_the_focus_and_the_dialog_has_a_name()
    {
        var page = Render(() => Ui.CommandDialog.Title("Commands")[Ui.DialogTrigger["Open"], Ui.Command[Ui.CommandInput, Ui.CommandList]]);

        Assert.NotNull(page.Find("[role=\"combobox\"]").Attribute("autofocus"));
        Assert.Equal(page.Find("h2").Attribute("id"), page.Find("dialog").Attribute("aria-labelledby"));
        Assert.Equal("Commands", page.TextOf("h2"));
    }
}
