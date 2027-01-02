using System.Text;
using System.Text.Json;

namespace Rask.Wire.Tests;

// WireJson is what every generated codec is built from, so a mistake here is a mistake in every message
// at once. The round-trips below pin the wire format itself: changing one of them changes what a
// released client and a released server agree on.
public sealed class WireJsonTests
{
    [Fact]
    public void A_decimal_on_the_wire_is_read_exactly_never_rounded_to_a_doubles_fifteen_digits()
    {
        const string sent = "0.30000000000000004";

        var read = Read(sent, static (ref Utf8JsonReader r) => WireJson.ReadDecimal(ref r, "p"));

        Assert.Equal(0.30000000000000004m, read);
    }

    [Fact]
    public void Scalars_round_trip_through_the_formats_the_wire_pins()
    {
        Assert.True(Read("true", static (ref Utf8JsonReader r) => WireJson.ReadBoolean(ref r, "p")));
        Assert.Equal("hi", Read("\"hi\"", static (ref Utf8JsonReader r) => WireJson.ReadString(ref r, "p")));
        Assert.Equal('x', Read("\"x\"", static (ref Utf8JsonReader r) => WireJson.ReadChar(ref r, "p")));
        Assert.Equal(42, Read("42", static (ref Utf8JsonReader r) => WireJson.ReadInt32(ref r, "p")));
        Assert.Equal(-7L, Read("-7", static (ref Utf8JsonReader r) => WireJson.ReadInt64(ref r, "p")));
        Assert.Equal(1.5, Read("1.5", static (ref Utf8JsonReader r) => WireJson.ReadDouble(ref r, "p")));
        Assert.Equal(2.25m, Read("2.25", static (ref Utf8JsonReader r) => WireJson.ReadDecimal(ref r, "p")));
        Assert.Equal(
            Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff"),
            Read("\"6f9619ff-8b86-d011-b42d-00c04fc964ff\"", static (ref Utf8JsonReader r) => WireJson.ReadGuid(ref r, "p")));
        Assert.Equal(
            new DateOnly(2026, 8, 18),
            Read("\"2026-08-18\"", static (ref Utf8JsonReader r) => WireJson.ReadDateOnly(ref r, "p")));
        Assert.Equal(
            new TimeSpan(1, 2, 3, 4),
            Read("\"1.02:03:04\"", static (ref Utf8JsonReader r) => WireJson.ReadTimeSpan(ref r, "p")));
        Assert.Equal(
            "abc"u8.ToArray(),
            Read("\"YWJj\"", static (ref Utf8JsonReader r) => WireJson.ReadBytes(ref r, "p")));
    }

    [Fact]
    public void The_writers_emit_exactly_what_the_readers_expect()
    {
        Assert.Equal("""{"p":"x"}""", Write(static w => WireJson.WriteCharValue(w, 'x')));
        Assert.Equal("""{"p":"1.02:03:04"}""", Write(static w => WireJson.WriteTimeSpanValue(w, new TimeSpan(1, 2, 3, 4))));
        Assert.Equal("""{"p":"2026-08-18"}""", Write(static w => WireJson.WriteDateOnlyValue(w, new DateOnly(2026, 8, 18))));
        Assert.Equal("""{"p":"09:30:00.0000000"}""", Write(static w => WireJson.WriteTimeOnlyValue(w, new TimeOnly(9, 30))));
        Assert.Equal("""{"p":"/a/b?c=1"}""", Write(static w => WireJson.WriteUriValue(w, new Uri("/a/b?c=1", UriKind.Relative))));
        Assert.Equal("""{"p":null}""", Write(static w => WireJson.WriteUriValue(w, null)));
    }

    [Fact]
    public void A_TimeSpan_survives_the_round_trip_it_is_written_for()
    {
        var original = new TimeSpan(5, 4, 3, 2, 1);

        var json = Write(w => WireJson.WriteTimeSpanValue(w, original));

        Assert.Equal(original, ReadProperty(json, static (ref Utf8JsonReader r) => WireJson.ReadTimeSpan(ref r, "p")));
    }

    [Fact]
    public void Null_reaches_a_nullable_reader_and_is_refused_by_a_required_one()
    {
        Assert.Null(Read("null", static (ref Utf8JsonReader r) => WireJson.ReadString(ref r, "p")));
        Assert.Null(Read("null", static (ref Utf8JsonReader r) => WireJson.ReadBytes(ref r, "p")));
        Assert.Null(Read("null", static (ref Utf8JsonReader r) => WireJson.ReadUri(ref r, "p")));

        var error = Assert.Throws<JsonException>(() =>
            Read("null", static (ref Utf8JsonReader r) => WireJson.ReadRequiredString(ref r, "p")));

        Assert.Contains("non-nullable", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wrong_token_names_the_property_and_what_was_expected()
    {
        var error = Assert.Throws<JsonException>(() =>
            Read("\"nope\"", static (ref Utf8JsonReader r) => WireJson.ReadInt32(ref r, "quantity")));

        Assert.Contains("quantity", error.Message, StringComparison.Ordinal);
        Assert.Contains("an int", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_number_out_of_range_says_so_rather_than_expected_a_number_got_a_number()
    {
        var error = Assert.Throws<JsonException>(() =>
            Read("99999", static (ref Utf8JsonReader r) => WireJson.ReadByte(ref r, "count")));

        Assert.Contains("outside the range", error.Message, StringComparison.Ordinal);
        Assert.Contains("count", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_multi_character_string_is_not_a_char()
    {
        var error = Assert.Throws<JsonException>(() =>
            Read("\"xy\"", static (ref Utf8JsonReader r) => WireJson.ReadChar(ref r, "initial")));

        Assert.Contains("one-character", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unparseable_date_or_duration_is_reported_against_its_property()
    {
        Assert.Contains("yyyy-MM-dd", Assert.Throws<JsonException>(() =>
            Read("\"18/08/2026\"", static (ref Utf8JsonReader r) => WireJson.ReadDateOnly(ref r, "p"))).Message,
            StringComparison.Ordinal);

        Assert.Contains("duration", Assert.Throws<JsonException>(() =>
            Read("\"soon\"", static (ref Utf8JsonReader r) => WireJson.ReadTimeSpan(ref r, "p"))).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_index_resolves_to_its_part_and_a_truncated_body_is_reported()
    {
        var file = RemoteFile.FromBytes("a.txt", null, [1]);

        Assert.Same(file, WireJson.ResolveFile([file], 0, "p"));
        Assert.Null(WireJson.ResolveFile([file], -1, "p"));

        var error = Assert.Throws<JsonException>(() => WireJson.ResolveFile([file], 3, "avatar"));
        Assert.Contains("avatar", error.Message, StringComparison.Ordinal);
        Assert.Contains("incomplete", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_the_receiver_does_not_know_is_skipped()
    {
        // The compatibility rule in one test: a sender that adds a property must not break a receiver
        // compiled before it existed.
        var json = """{"known":1,"added":{"nested":[1,2,3]},"after":2}"""u8.ToArray();
        var reader = new Utf8JsonReader(json);

        reader.Read();
        var seen = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString()!;
            reader.Read();
            if (name == "added")
            {
                WireJson.SkipValue(ref reader);
                continue;
            }

            seen.Add($"{name}={WireJson.ReadInt32(ref reader, name)}");
        }

        Assert.Equal(["known=1", "after=2"], seen);
    }

    [Fact]
    public void The_shape_guards_reject_a_scalar_where_a_structure_belongs()
    {
        Assert.Throws<JsonException>(() =>
            Read("5", static (ref Utf8JsonReader r) =>
            {
                WireJson.ExpectStartObject(ref r, "p");
                return 0;
            }));

        Assert.Throws<JsonException>(() =>
            Read("5", static (ref Utf8JsonReader r) =>
            {
                WireJson.ExpectStartArray(ref r, "p");
                return 0;
            }));
    }

    [Fact]
    public void Every_width_of_number_reads_what_it_holds()
    {
        var read = (
            Read("7", static (ref Utf8JsonReader r) => WireJson.ReadByte(ref r, "p")),
            Read("-7", static (ref Utf8JsonReader r) => WireJson.ReadSByte(ref r, "p")),
            Read("-300", static (ref Utf8JsonReader r) => WireJson.ReadInt16(ref r, "p")),
            Read("60000", static (ref Utf8JsonReader r) => WireJson.ReadUInt16(ref r, "p")),
            Read("4000000000", static (ref Utf8JsonReader r) => WireJson.ReadUInt32(ref r, "p")),
            Read("18000000000000000000", static (ref Utf8JsonReader r) => WireJson.ReadUInt64(ref r, "p")),
            Read("1.5", static (ref Utf8JsonReader r) => WireJson.ReadSingle(ref r, "p")));

        Assert.Equal(((byte)7, (sbyte)-7, (short)-300, (ushort)60000, 4000000000u, 18000000000000000000ul, 1.5f), read);
    }

    [Fact]
    public void A_boolean_a_string_and_a_moment_kind_read_their_other_forms()
    {
        var no = Read("false", static (ref Utf8JsonReader r) => WireJson.ReadBoolean(ref r, "p"));
        var none = Read("null", static (ref Utf8JsonReader r) => WireJson.ReadString(ref r, "p"));
        var when = Read("\"2026-08-18T09:30:00Z\"", static (ref Utf8JsonReader r) => WireJson.ReadDateTime(ref r, "p"));
        var offset = Read("\"2026-08-18T09:30:00+02:00\"", static (ref Utf8JsonReader r) => WireJson.ReadDateTimeOffset(ref r, "p"));
        var time = Read("\"09:30:00\"", static (ref Utf8JsonReader r) => WireJson.ReadTimeOnly(ref r, "p"));
        var uri = Read("\"https://rask.sh/a\"", static (ref Utf8JsonReader r) => WireJson.ReadUri(ref r, "p"));
        var noBytes = Read("null", static (ref Utf8JsonReader r) => WireJson.ReadBytes(ref r, "p"));

        Assert.False(no);
        Assert.Null(none);
        Assert.Equal(new DateTime(2026, 8, 18, 9, 30, 0, DateTimeKind.Utc), when.ToUniversalTime());
        Assert.Equal(TimeSpan.FromHours(2), offset.Offset);
        Assert.Equal(new TimeOnly(9, 30), time);
        Assert.Equal(new Uri("https://rask.sh/a"), uri);
        Assert.Null(noBytes);
    }

    [Theory]
    [InlineData("\"yes\"", "boolean")]
    [InlineData("12", "string")]
    [InlineData("\"xy\"", "char")]
    [InlineData("\"7\"", "sbyte")]
    [InlineData("70000", "short")]
    [InlineData("-1", "ushort")]
    [InlineData("-1", "uint")]
    [InlineData("-1", "ulong")]
    [InlineData("\"1.5\"", "float")]
    [InlineData("\"not a date\"", "datetime")]
    [InlineData("12", "offset")]
    [InlineData("\"25:99\"", "time")]
    [InlineData("12", "uri")]
    [InlineData("12", "bytes")]
    [InlineData("null", "required")]
    public void A_value_of_the_wrong_shape_is_refused_naming_the_property(string sent, string kind)
    {
        var refused = Record.Exception(() => ReadAs(sent, kind));

        var json = Assert.IsAssignableFrom<JsonException>(refused);
        Assert.Contains("'p'", json.Message, StringComparison.Ordinal);
    }

    private static object? ReadAs(string json, string kind) => kind switch
    {
        "boolean" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadBoolean(ref r, "p")),
        "string" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadString(ref r, "p")),
        "char" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadChar(ref r, "p")),
        "sbyte" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadSByte(ref r, "p")),
        "short" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadInt16(ref r, "p")),
        "ushort" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadUInt16(ref r, "p")),
        "uint" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadUInt32(ref r, "p")),
        "ulong" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadUInt64(ref r, "p")),
        "float" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadSingle(ref r, "p")),
        "datetime" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadDateTime(ref r, "p")),
        "offset" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadDateTimeOffset(ref r, "p")),
        "time" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadTimeOnly(ref r, "p")),
        "uri" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadUri(ref r, "p")),
        "bytes" => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadBytes(ref r, "p")),
        _ => Read(json, static (ref Utf8JsonReader r) => WireJson.ReadRequiredString(ref r, "p")),
    };

    private delegate T ReadValue<out T>(ref Utf8JsonReader reader);

    // Positions a reader on a bare JSON value, the state a codec's scalar readers are always called in.
    private static T Read<T>(string json, ReadValue<T> read)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read();
        return read(ref reader);
    }

    // Positions a reader on the value of the single property "p" of an object.
    private static T ReadProperty<T>(string json, ReadValue<T> read)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read();
        reader.Read();
        reader.Read();
        return read(ref reader);
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("p");
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
