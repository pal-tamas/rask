using Rask.Testing;

namespace UiTests;

/// <summary>A box posts under its name once, ticked, and not at all otherwise: no hidden <c>false</c> stands ahead of it, so the first value posted is its own.</summary>
public sealed partial class PostedOnceTests : ComponentTest
{
    private readonly Answers _answers = new();
    private IReadOnlyList<string>? _posted;

    [Theory]
    [InlineData("plain")]
    [InlineData("checkbox")]
    [InlineData("switch")]
    public async Task A_ticked_box_posts_one_value(string kind)
    {
        var page = Render(() => Form.Model(_answers).OnAnySubmit(posted => _posted = posted.GetAll("terms"))[
            kind switch
            {
                "plain" => Input.Of<bool>().Type(InputType.Checkbox).Name("terms").Checked(true),
                "checkbox" => Ui.Checkbox.Name("terms").Checked(),
                _ => (Component)Ui.Switch.Name("terms").Checked(),
            },
            Button.Type(ButtonType.Submit)["Send"]]);

        await page.Click("Send");

        Assert.Single(page.FindAll("[name=\"terms\"]"));
        Assert.Single(_posted!);
    }

    private sealed class Answers;

    [Fact]
    public void A_code_in_cells_is_posted_under_its_name_by_one_field()
    {
        var page = Render(() => Ui.InputOTP.Name("code").MaxLength(4));

        Assert.Equal("hidden", Assert.Single(page.FindAll("[name]")).Attribute("type"));
        Assert.Equal("code", page.Find("input[type=\"hidden\"]").Attribute("name"));
    }
}
