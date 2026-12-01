using Rask.Core;
using Rask.Core.Forms;
using Rask.Testing;
using Rask.Values;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>One file bound to a form's member: the upload while it is empty, the file and its remove button once picked.</summary>
public partial class UiFilePickerTests
{
    private sealed class Registration
    {
        public Upload? Scan { get; set; }
    }

    [Fact]
    public void An_empty_picker_is_a_labelled_upload_with_its_dropzone()
    {
        var registration = new Registration();

        var html = Ui.FilePicker.Bind(() => registration.Scan).Label("Scan").Heading("Drop the scan here").ToHtml();

        Assert.Contains("type=\"file\"", html, StringComparison.Ordinal);
        Assert.Contains("Drop the scan here", html, StringComparison.Ordinal);
        Assert.Contains(">Scan<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ui-file-item", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_picked_file_is_drawn_as_its_item_with_a_button_that_removes_it()
    {
        var registration = new Registration { Scan = Upload.Of("scan.pdf", new byte[2048], "application/pdf") };

        var html = Ui.FilePicker.Bind(() => registration.Scan).Label("Scan").ToHtml();

        Assert.Contains("data-ui-file-item", html, StringComparison.Ordinal);
        Assert.Contains("scan.pdf", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Remove file: scan.pdf\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"file\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bound_field_over_a_picked_file_member_draws_a_picker()
    {
        var registration = new Registration();

        var html = Ui.Field.Bind(() => registration.Scan).Label("Scan").ToHtml();

        Assert.Contains("data-ui-file-picker", html, StringComparison.Ordinal);
        Assert.Contains("type=\"file\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picked_file_is_read_whole_and_a_larger_one_is_refused()
    {
        var file = new TestFile("scan.pdf", new byte[300]);

        var picked = await Upload.Read(file, maxSize: 1_000, TestContext.Current.CancellationToken);

        Assert.Equal(300, picked.Size);
        Assert.Equal("scan.pdf", picked.Name);
        await Assert.ThrowsAsync<IOException>(() => Upload.Read(file, maxSize: 100, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_picker_over_a_file_value_objects_field_takes_its_types()
    {
        var invoice = new Invoice();

        var html = Ui.FilePicker.Bind(() => invoice.Scan).Label("Scan").ToHtml();

        Assert.Contains("accept=\".pdf\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_its_rules_refuse_by_name_is_told_under_the_field_and_never_read()
    {
        var files = new TestFileBackend();
        files.Add("setup.exe", "MZ");
        var invoice = new Invoice();
        var page = Page.Render(() => Ui.FilePicker.Bind(() => invoice.Scan).Label("Scan").Id("scan"), TestServiceProvider.With<IBrowserFileBackend>(files));

        await page.On("#scan").Files(files);

        Assert.Null(invoice.Scan);
        Assert.Contains("Only a PDF.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_its_rules_take_is_read_into_the_field()
    {
        var files = new TestFileBackend();
        files.Add("invoice.pdf", "%PDF-1.7");
        var invoice = new Invoice();
        var page = Page.Render(() => Ui.FilePicker.Bind(() => invoice.Scan).Label("Scan").Id("scan"), TestServiceProvider.With<IBrowserFileBackend>(files));

        await page.On("#scan").Files(files);

        Assert.Equal("invoice.pdf", invoice.Scan?.Name);
        Assert.DoesNotContain("Only a PDF.", page.Html, StringComparison.Ordinal);
    }

    // A model whose Scan is a file value object's field, as a generated form registers it.
    private sealed class Invoice
    {
        static Invoice() =>
            RaskValidation.RegisterFieldShapes(typeof(Invoice), static name => name == nameof(Scan)
                ? new FieldShape(FieldKind.File)
                {
                    Accept = ".pdf",
                    MaxSize = 1024,
                    FileRefusal = static (file, _) => file.EndsWith(".pdf", StringComparison.Ordinal) ? null : "Only a PDF.",
                }
                : null);

        public Upload? Scan { get; set; }
    }

    private sealed class TestFile(string name, byte[] content) : IRaskFile
    {
        public string Name { get; } = name;

        public long Size => content.LongLength;

        public string ContentType => "application/pdf";

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public Stream OpenReadStream(long maxAllowedSize = 512 * 1024, CancellationToken cancellationToken = default) =>
            new MemoryStream(content, writable: false);
    }
}
