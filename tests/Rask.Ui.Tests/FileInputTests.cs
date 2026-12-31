using Rask.Core.Browser;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

public sealed partial class FileInputTests : ComponentTest
{
    private readonly Registration _registration = new();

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

    [Fact]
    public async Task A_field_over_a_file_reads_the_one_picked_into_its_member()
    {
        var files = new TestFileBackend();
        files.Add("scan.pdf", "%PDF");
        var page = Rendered.Render(() => Form.Model(_registration)[Ui.Field.Bind(() => _registration.Scan)], TestServiceProvider.With<IBrowserFileBackend>(files));

        await page.On("input[type=\"file\"]").Files(files);

        Assert.Equal("scan.pdf", _registration.Scan?.Name);
        Assert.Contains(">Scan<", page.Html, StringComparison.Ordinal);
    }

    private sealed class Registration
    {
        public Upload? Scan { get; set; }
    }
}
