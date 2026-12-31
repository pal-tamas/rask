using Rask.Testing;

namespace UiTests;

public sealed partial class FileInputTests : ComponentTest
{
    [Fact]
    public void An_input_that_hears_files_is_a_file_input_in_the_kits_look()
    {
        var page = Render(Ui.Input.Id("report").Accept(".csv").Multiple().OnFiles(_ => { }));

        var input = page.Find("#report");

        Assert.Equal("file", input.Attribute("type"));
        Assert.Equal(".csv", input.Attribute("accept"));
        Assert.True(input.Attributes.ContainsKey("multiple"));
        Assert.Contains("ui-input", input.Attribute("class"), StringComparison.Ordinal);
    }
}
