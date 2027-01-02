using Rask.Testing;

namespace UiTests;

/// <summary>A second <c>.Aria(…)</c> or <c>.Data(…)</c> adds its names, on a part of the kit and on a bound control as on any element.</summary>
public sealed partial class AddedNamesTests : ComponentTest
{
    private readonly Note _note = new();

    [Fact]
    public void A_part_says_the_names_of_both_steps()
    {
        var button = Render(Ui.Button.Id("bold").Aria("label", "Bold").Data("a", "1").Aria("pressed", "true").Data("b", "2")["B"]).Find("#bold");

        Assert.Equal(("Bold", "true", "1", "2"), (button.Attribute("aria-label"), button.Attribute("aria-pressed"), button.Attribute("data-a"), button.Attribute("data-b")));
    }

    [Fact]
    public void A_bound_control_says_the_names_of_both_steps()
    {
        var input = Render(Ui.Input.Bind(() => _note.Text).Id("text").Aria("label", "Note").Data("a", "1").Aria("keyshortcuts", "n").Data("b", "2")).Find("#text");

        Assert.Equal(("Note", "n", "1", "2"), (input.Attribute("aria-label"), input.Attribute("aria-keyshortcuts"), input.Attribute("data-a"), input.Attribute("data-b")));
    }

    private sealed class Note
    {
        public string Text { get; set; } = "";
    }
}
