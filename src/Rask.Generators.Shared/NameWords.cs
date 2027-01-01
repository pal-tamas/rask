using System.Text;

namespace Rask.Generators.Shared;

/// <summary>What a reader sees of a name in code that nobody gave words: shared by Rask.Core and the generators, so a list written at build time says the same.</summary>
internal static class NameWords
{
    /// <summary>VehicleCategory → "Vehicle category": a word at every capital that starts one.</summary>
    public static string Of(string name)
    {
        var words = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var letter = name[i];
            if (i > 0 && char.IsUpper(letter) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                words.Append(' ').Append(char.ToLowerInvariant(letter));
                continue;
            }

            words.Append(letter);
        }

        return words.ToString();
    }
}
