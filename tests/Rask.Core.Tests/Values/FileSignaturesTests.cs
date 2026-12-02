using System.Text;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>
///     The magic numbers a <see cref="FileValue" /> checks an upload's bytes against: every shape the table holds — one
///     mark, alternatives, two marks at two offsets — and the bytes that only look like them.
/// </summary>
public sealed class FileSignaturesTests
{
    [Theory]
    [InlineData(".gif", "GIF87a....")]
    [InlineData(".gif", "GIF89a....")]
    [InlineData(".webp", "RIFF\u0010\0\0\0WEBPVP8 ")]
    [InlineData(".mp4", "\0\0\0\u0018ftypmp42")]
    [InlineData(".tiff", "MM\0*....")]
    public void A_file_whose_bytes_are_its_types_own_is_kept(string extension, string bytes)
    {
        var content = Encoding.Latin1.GetBytes(bytes);

        var kept = FileSignatures.Matches(extension, content);

        Assert.True(kept);
    }

    [Theory]
    [InlineData(".docx", new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 })]
    [InlineData(".xlsx", new byte[] { 0x50, 0x4B, 0x05, 0x06, 0x00, 0x00 })]
    [InlineData(".doc", new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00 })]
    public void An_office_file_is_kept_by_its_container_s_signature(string extension, byte[] content)
    {
        var kept = FileSignatures.Matches(extension, content);

        Assert.True(kept);
    }

    [Theory]
    [InlineData(".gif", "GIF88a....")]
    [InlineData(".webp", "RIFF\u0010\0\0\0WAVEfmt ")]
    [InlineData(".webp", "RIFF\u0010\0\0")]
    [InlineData(".png", "\u0089PN")]
    [InlineData(".docx", "%PDF-1.7")]
    [InlineData(".doc", "PK\u0003\u0004")]
    public void Bytes_that_only_start_like_the_type_or_end_too_soon_are_refused(string extension, string bytes)
    {
        var content = Encoding.Latin1.GetBytes(bytes);

        var kept = FileSignatures.Matches(extension, content);

        Assert.False(kept);
    }

    [Fact]
    public void A_type_with_no_signature_is_judged_by_its_name_alone()
    {
        var content = "MZ\u0090\0"u8.ToArray();

        var kept = FileSignatures.Matches(".csv", content);

        Assert.True(kept);
    }
}
