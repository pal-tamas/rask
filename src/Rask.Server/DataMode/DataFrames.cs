using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Rask.Server.DataMode;

/// <summary>The frames the server sends on a data channel, each one JSON object written through a JSON writer.</summary>
/// <remarks>
///     <list type="bullet">
///         <item><c>{"type":"ready","session":…,"contract":…}</c> — the hello was taken; <c>session</c> is what a
///         later hello names to come back to the same channel. Over HTTP it also carries the stream's
///         <c>generation</c> and the <c>limit</c> a POST packs its frames within.</item>
///         <item><c>{"type":"reply","id":N,"ok":…}</c>, <c>"refused":{"kind","sentence"}</c>,
///         <c>"fault":{"reference"}</c> or <c>"unknown":true</c> — the answer to call <c>N</c>.</item>
///         <item><c>{"type":"part","id":N,"seq":i,"of":n,"data":…}</c> — one piece of a reply too large for one
///         frame: the <c>data</c> of every piece, joined in <c>seq</c> order, is the reply frame's text.</item>
///         <item><c>{"type":"rebuild","contract":…}</c> — the page was built against another contract; nothing it
///         sends is run.</item>
///     </list>
/// </remarks>
internal static class DataFrames
{
    /// <summary>The largest piece of a reply one <c>part</c> carries when the page named no limit, in characters.</summary>
    internal const int DefaultPieceChars = 32 * 1024;

    /// <summary>The smallest piece, whatever the page asked for: below it the framing outweighs the data.</summary>
    internal const int MinimumPieceChars = 64;

    public static byte[] Ready(string session, string contract, int? generation = null, int? limit = null) =>
        Write(writer =>
        {
            writer.WriteString("type"u8, "ready"u8);
            writer.WriteString("session"u8, session);
            writer.WriteString("contract"u8, contract);
            if (generation is { } g)
            {
                writer.WriteNumber("generation"u8, g);
            }

            if (limit is { } l)
            {
                writer.WriteNumber("limit"u8, l);
            }
        });

    public static byte[] Rebuild(string contract) =>
        Write(writer =>
        {
            writer.WriteString("type"u8, "rebuild"u8);
            writer.WriteString("contract"u8, contract);
        });

    public static byte[] Reply(long id, DataReply reply) =>
        Write(writer =>
        {
            writer.WriteString("type"u8, "reply"u8);
            writer.WriteNumber("id"u8, id);
            switch (reply)
            {
                case DataReply.Ok ok:
                    writer.WritePropertyName("ok"u8);
                    writer.WriteRawValue(ok.Json.Span);
                    break;
                case DataReply.Refused refused:
                    writer.WriteStartObject("refused"u8);
                    writer.WriteString("kind"u8, refused.Kind);
                    writer.WriteString("sentence"u8, refused.Sentence);
                    writer.WriteEndObject();
                    break;
                case DataReply.Fault fault:
                    writer.WriteStartObject("fault"u8);
                    writer.WriteString("reference"u8, fault.Reference);
                    writer.WriteEndObject();
                    break;
                default:
                    writer.WriteBoolean("unknown"u8, true);
                    break;
            }
        });

    /// <summary>
    ///     <paramref name="frame" /> as it goes on the wire: itself when it fits in <paramref name="pieceChars" />,
    ///     else its text cut into <c>part</c> frames — never between the two halves of a surrogate pair.
    /// </summary>
    public static IReadOnlyList<byte[]> Pieces(long id, byte[] frame, int pieceChars)
    {
        if (frame.Length <= pieceChars)
        {
            return [frame];
        }

        var text = Encoding.UTF8.GetString(frame);
        var cuts = new List<(int Start, int Length)>();
        for (var start = 0; start < text.Length;)
        {
            var length = Math.Min(pieceChars, text.Length - start);
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
            {
                length--;
            }

            cuts.Add((start, length));
            start += length;
        }

        var pieces = new byte[cuts.Count][];
        for (var seq = 0; seq < cuts.Count; seq++)
        {
            var (start, length) = cuts[seq];
            var index = seq;
            pieces[seq] = Write(writer =>
            {
                writer.WriteString("type"u8, "part"u8);
                writer.WriteNumber("id"u8, id);
                writer.WriteNumber("seq"u8, index);
                writer.WriteNumber("of"u8, cuts.Count);
                writer.WriteString("data"u8, text.AsSpan(start, length));
            });
        }

        return pieces;
    }

    /// <summary>The piece size a page's <c>limit</c> asks for: half of it, for the escaping a piece's text takes.</summary>
    public static int PieceCharsFor(long? limit) =>
        limit is { } asked and > 0
            ? (int)Math.Clamp(asked / 2, MinimumPieceChars, DefaultPieceChars)
            : DefaultPieceChars;

    private static byte[] Write(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
