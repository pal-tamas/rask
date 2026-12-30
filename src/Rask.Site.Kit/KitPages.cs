namespace Rask.Site.Kit;

/// <summary>The kit's pages: one for each component of shadcn's, in the order its menu has them.</summary>
public static partial class KitPages
{
    /// <summary>The page at <paramref name="address" />, or null.</summary>
    public static KitPageEntry? Find(string address) => All.FirstOrDefault(page => string.Equals(page.Address, address, StringComparison.Ordinal));

    /// <summary>The pages <paramref name="typed" /> finds: by their names first, then by what they are and their sections.</summary>
    public static IReadOnlyList<KitPageEntry> Search(string typed)
    {
        var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. All.Where(page => Array.TrueForAll(words, word => Says(page.Title, word) || Says(page.Address, word) || Says(page.Description, word) || page.Headings.Any(h => Says(h.Text, word))))
            .OrderByDescending(page => page.Title.StartsWith(typed.Trim(), StringComparison.OrdinalIgnoreCase)).ThenByDescending(page => Array.TrueForAll(words, word => Says(page.Title, word)))];

        static bool Says(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The whole page as Markdown, title and all: what the site serves beside it for whoever reads no HTML.</summary>
    public static string Markdown(string address)
    {
        using var file = typeof(KitPages).Assembly.GetManifestResourceStream($"kit/{address}.md") ?? throw new ArgumentException($"The kit has no page {address}.", nameof(address));
        using var text = new StreamReader(file);
        return text.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>The page without its title and the line under it, which its header draws.</summary>
    internal static string Body(string address) => Markdown(address).Split("\n\n", 3) is [_, _, var body] ? body : "";
}
