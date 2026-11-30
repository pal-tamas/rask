using System.Collections.Frozen;

namespace Rask.Values;

/// <summary>
///     The bytes a file of a known type starts with — its magic number — by extension: what a <see cref="FileValue" />
///     checks its bytes against, so a renamed file (<c>invoice.exe</c> saved as <c>invoice.pdf</c>) is refused. An
///     extension not named here (<c>.txt</c>, <c>.csv</c>, <c>.xml</c>) has no signature, and its name alone is checked.
/// </summary>
internal static class FileSignatures
{
    // Each extension's alternatives: one of them matches, every part of that one at its offset.
    private static readonly FrozenDictionary<string, Mark[][]> Known = Build();

    /// <summary>Whether <paramref name="content" /> is what a file of <paramref name="extension" /> starts with.</summary>
    /// <param name="extension">The file's extension, with its dot, in small letters: <c>.pdf</c>.</param>
    /// <param name="content">The file's bytes.</param>
    /// <returns>False only for a type this knows whose bytes are not its own; true for every type it does not know.</returns>
    internal static bool Matches(string extension, ReadOnlySpan<byte> content)
    {
        if (!Known.TryGetValue(extension, out var alternatives))
        {
            return true;
        }

        foreach (var marks in alternatives)
        {
            if (All(marks, content))
            {
                return true;
            }
        }

        return false;
    }

    private static bool All(Mark[] marks, ReadOnlySpan<byte> content)
    {
        foreach (var mark in marks)
        {
            if (content.Length < mark.Offset + mark.Bytes.Length || !content.Slice(mark.Offset, mark.Bytes.Length).SequenceEqual(mark.Bytes))
            {
                return false;
            }
        }

        return true;
    }

    private static FrozenDictionary<string, Mark[][]> Build()
    {
        Mark[][] zip = [[new(0, [0x50, 0x4B, 0x03, 0x04])], [new(0, [0x50, 0x4B, 0x05, 0x06])], [new(0, [0x50, 0x4B, 0x07, 0x08])]];
        Mark[][] ole = [[new(0, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])]];
        Mark[][] jpeg = [[new(0, [0xFF, 0xD8, 0xFF])]];
        Mark[][] tiff = [[new(0, [0x49, 0x49, 0x2A, 0x00])], [new(0, [0x4D, 0x4D, 0x00, 0x2A])]];
        Mark[][] isoMedia = [[new(4, "ftyp"u8.ToArray())]];

        return new Dictionary<string, Mark[][]>(StringComparer.Ordinal)
        {
            [".pdf"] = [[new(0, "%PDF-"u8.ToArray())]],
            [".png"] = [[new(0, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])]],
            [".jpg"] = jpeg,
            [".jpeg"] = jpeg,
            [".gif"] = [[new(0, "GIF87a"u8.ToArray())], [new(0, "GIF89a"u8.ToArray())]],
            [".webp"] = [[new(0, "RIFF"u8.ToArray()), new(8, "WEBP"u8.ToArray())]],
            [".bmp"] = [[new(0, "BM"u8.ToArray())]],
            [".tif"] = tiff,
            [".tiff"] = tiff,
            [".zip"] = zip,
            [".docx"] = zip,
            [".xlsx"] = zip,
            [".pptx"] = zip,
            [".odt"] = zip,
            [".ods"] = zip,
            [".odp"] = zip,
            [".doc"] = ole,
            [".xls"] = ole,
            [".ppt"] = ole,
            [".msg"] = ole,
            [".gz"] = [[new(0, [0x1F, 0x8B])]],
            [".7z"] = [[new(0, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C])]],
            [".rar"] = [[new(0, "Rar!\u001A\u0007"u8.ToArray())]],
            [".mp4"] = isoMedia,
            [".mov"] = isoMedia,
            [".heic"] = isoMedia,
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

    // Bytes a file holds at an offset.
    private readonly record struct Mark(int Offset, byte[] Bytes);
}
