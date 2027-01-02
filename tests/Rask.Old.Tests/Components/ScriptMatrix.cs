using System.Globalization;
using System.Text.Json;

namespace Rask.OldTests.Components;

/// <summary>
///     A case table both writers of the same thing run: the C# answer of each case beside the one its TypeScript copy
///     reported for it, through a script fixture (<c>ScriptFixture.Run</c>).
/// </summary>
/// <remarks>
///     A case's answer is a list of words. The fixture reports one list per case, in the table's order: a string as it
///     stands, a number as its shortest round trip, and <c>null</c> — what <c>JSON.stringify</c> makes of NaN — as
///     <c>NaN</c>, so a double reads the same on both sides.
/// </remarks>
internal static class ScriptMatrix
{
    /// <summary>One case: its name for a failure message, what the fixture is handed, and the C# answer.</summary>
    internal sealed record Case(string Name, object Input, IReadOnlyList<string> Expected);

    /// <summary>The cases' inputs, as the fixture reads them.</summary>
    internal static string Inputs(IEnumerable<Case> cases) => JsonSerializer.Serialize(cases.Select(one => one.Input));

    /// <summary>A number as both sides write it: the shortest text that reads back as the same double, zero unsigned.</summary>
    internal static string Number(double number) =>
        number == 0 ? "0" : number.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Every case the script answered otherwise than the C#, named, with both answers.</summary>
    internal static List<string> Drift(IReadOnlyList<Case> cases, JsonElement answers)
    {
        var reported = answers.EnumerateArray().Select(Words).ToList();
        if (reported.Count != cases.Count)
        {
            return [$"{cases.Count} cases, but the script answered {reported.Count}"];
        }

        return [.. cases.Zip(reported)
            .Where(pair => !pair.First.Expected.SequenceEqual(pair.Second, StringComparer.Ordinal))
            .Select(pair => $"{pair.First.Name}: C# \"{string.Join(" | ", pair.First.Expected)}\", script \"{string.Join(" | ", pair.Second)}\"")];
    }

    /// <summary>The failure message: how many of how many drifted, and the first of them.</summary>
    internal static string Report(IReadOnlyList<Case> cases, List<string> drift) =>
        $"{drift.Count} of {cases.Count} cases drift:\n{string.Join('\n', drift.Take(50))}";

    private static List<string> Words(JsonElement answer) => [.. answer.EnumerateArray().Select(Word)];

    private static string Word(JsonElement word) => word.ValueKind switch
    {
        JsonValueKind.String => word.GetString()!,
        JsonValueKind.Number => Number(word.GetDouble()),
        JsonValueKind.Null => "NaN",
        _ => word.GetRawText(),
    };
}
