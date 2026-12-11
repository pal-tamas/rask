using Rask.Core.Forms;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A scan of an invoice: a PDF or a JPEG of at most a kilobyte.</summary>
public sealed partial record ScanFile(Upload File) : FileValue(File, MaxSize: 1.Kilobyte, Types: ["PDF", ".jpg"]);

/// <summary>Any file at all.</summary>
public sealed partial record AnyFile(Upload File) : FileValue(File);

/// <summary>A scan that says one sentence of its own, whatever it breaks.</summary>
public sealed partial record WordedScan(Upload File) : FileValue(File, MaxSize: 10, Types: [".pdf"], Message: "Not a good file.");

/// <summary>A scan whose limits the configuration moves.</summary>
public sealed partial record ConfiguredScan(Upload File) : FileValue(File, MaxSize: 10, Types: [".pdf"]);

// A file value object checks the file it is handed as it is made — not empty, at most its size, one of its extensions,
// and bytes that start as a file of that extension does — and tells a control its rules before a byte is read.
public sealed class FileValueTests
{
    private static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, .. new byte[100]];

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[100]];

    [Fact]
    public void A_pdf_whose_bytes_start_as_a_pdf_is_kept()
    {
        var upload = Upload.Of("invoice.PDF", Pdf, "application/pdf");

        var scan = ScanFile.Create(upload);

        Assert.Same(upload, scan.File);
        Assert.Equal("invoice.PDF", scan.ToString());
    }

    [Fact]
    public void An_empty_file_is_refused()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => ScanFile.Create(Upload.Of("invoice.pdf", []), "Scan"));

        Assert.Equal("The file is empty.", Assert.Single(refused.Failures).Message);
        Assert.Equal("Scan", Assert.Single(refused.Failures[0].Fields));
    }

    [Fact]
    public void A_file_larger_than_its_most_is_refused_with_the_size_written_out()
    {
        var big = Upload.Of("invoice.pdf", [.. "%PDF-"u8, .. new byte[2048]]);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => ScanFile.Create(big));

        Assert.Equal("The file may be at most 1 KB.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void A_file_of_another_extension_is_refused_naming_the_types_it_takes()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => ScanFile.Create(Upload.Of("invoice.exe", Pdf)));

        Assert.Equal("Choose a file of type .pdf, .jpg.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void A_file_named_as_a_pdf_whose_bytes_are_no_pdf_is_refused()
    {
        var accepted = ScanFile.TryCreate(Upload.Of("invoice.pdf", Jpeg), out var scan, out var problems);

        Assert.False(accepted);
        Assert.Null(scan);
        Assert.Equal("The file's content is not a .pdf file.", Assert.Single(problems).Message);
        Assert.True(ScanFile.TryCreate(Upload.Of("photo.jpg", Jpeg), out _, out _));
    }

    [Fact]
    public void A_type_with_no_known_signature_is_checked_by_its_name_alone()
    {
        var csv = Upload.Of("rows.csv", "a,b\n1,2\n"u8.ToArray(), "text/csv");

        var file = AnyFile.Create(csv);

        Assert.Equal("rows.csv", file.File.Name);
    }

    [Fact]
    public void No_file_is_told_it_is_required_and_an_optional_one_is_nothing()
    {
        var problems = ScanFile.__Problems(null);

        var optional = ScanFile.CreateOptional(null);

        Assert.Equal("This field is required.", Assert.Single(problems));
        Assert.Null(optional);
    }

    [Fact]
    public void Its_own_message_is_said_once_however_many_rules_the_file_breaks()
    {
        var refused = Assert.ThrowsAny<UnprocessableContent>(() => WordedScan.Create(Upload.Of("huge.exe", new byte[100])));

        Assert.Equal("Not a good file.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void Its_field_tells_a_control_the_types_the_size_and_what_a_file_is_told_before_it_is_read()
    {
        var field = ScanFile.__Field;

        Assert.Equal(FieldKind.File, field.Kind);
        Assert.Equal(".pdf,.jpg", field.Accept);
        Assert.Equal(1024, field.MaxSize);
        Assert.Equal("Choose a file of type .pdf, .jpg.", field.FileRefusal!("setup.exe", 10));
        Assert.Equal("The file may be at most 1 KB.", field.FileRefusal("invoice.pdf", 5000));
        Assert.Null(field.FileRefusal("invoice.pdf", 500));
    }

    [Fact]
    public void What_the_configuration_says_wins_over_what_it_declares()
    {
        UploadLimits.Set([KeyValuePair.Create("configuredscan", new UploadLimits.Limit(2.Kilobytes, FileRules.Extensions(["png"])))]);
        try
        {
            var png = Upload.Of("photo.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[1000]]);

            var scan = ConfiguredScan.Create(png);

            Assert.Equal("photo.png", scan.File.Name);
            Assert.Equal(".png", ConfiguredScan.__Field.Accept);
            Assert.ThrowsAny<UnprocessableContent>(() => ConfiguredScan.Create(Upload.Of("invoice.pdf", Pdf)));
        }
        finally
        {
            UploadLimits.Set([]);
        }
    }
}
