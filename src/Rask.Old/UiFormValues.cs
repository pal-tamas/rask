using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Rask.Old;

/// <summary>
///     The answers a control the browser holds carries in its one bound field: their form values, as a JSON array of
///     strings — <c>[]</c> for none, so an option whose value is the empty string is still one answer.
/// </summary>
/// <remarks>Written and read by hand, with no serializer to trim: <c>src/Rask.Site</c> publishes with no IL warnings.</remarks>
internal static class UiFormValues
{
    /// <summary>
    ///     The field's value for <paramref name="values" />, letter for letter what the browser's <c>JSON.stringify</c> writes
    ///     for them: the browser compares the text it wrote with the one a render brings back, to say whether a form has
    ///     something unsaved (rask-hooks/leave.ts). No encoder of .NET's writes it: each escapes an emoji.
    /// </summary>
    /// <param name="values">The answers' form values, in order.</param>
    internal static string Write(IEnumerable<string> values)
    {
        var field = new StringBuilder("[");
        foreach (var value in values)
        {
            field.Append(field.Length > 1 ? ",\"" : "\"");
            for (var i = 0; i < value.Length; i++)
            {
                // Half an emoji is written as its code; a whole one as itself.
                var paired = char.IsSurrogatePair(value, Math.Max(0, i - (char.IsLowSurrogate(value[i]) ? 1 : 0)));
                _ = paired && char.IsSurrogate(value[i]) ? field.Append(value[i]) : Append(field, value[i]);
            }

            field.Append('"');
        }

        return field.Append(']').ToString();
    }

    private static StringBuilder Append(StringBuilder field, char c) => c switch
    {
        '"' or '\\' => field.Append('\\').Append(c),
        '\b' => field.Append("\\b"),
        '\f' => field.Append("\\f"),
        '\n' => field.Append("\\n"),
        '\r' => field.Append("\\r"),
        '\t' => field.Append("\\t"),
        < ' ' or (>= '\uD800' and <= '\uDFFF') => field.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
        _ => field.Append(c),
    };

    /// <summary>The form values the field says, or none when it says something that is not such an array.</summary>
    /// <param name="field">What the browser sent.</param>
    internal static IReadOnlyList<string> Read(string? field)
    {
        if (string.IsNullOrEmpty(field))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(field);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return [.. document.RootElement.EnumerateArray()
                .Where(static item => item.ValueKind == JsonValueKind.String)
                .Select(static item => item.GetString()!)];
        }
        catch (JsonException)
        {
            // Anything the browser can send arrives here: a field that does not parse holds no answer.
            return [];
        }
    }
}
