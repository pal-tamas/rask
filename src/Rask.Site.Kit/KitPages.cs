namespace Rask.Site.Kit;

/// <summary>The kit's pages: one for each component of shadcn's, in the order its menu has them.</summary>
public static partial class KitPages
{
    /// <summary>Where an app that carries the pages' Markdown itself has it, by resource name (<c>kit/button.md</c>); the kit's own is read where it has none.</summary>
    internal static Func<string, Stream?>? Source { get; set; }

    /// <summary>The page at <paramref name="address" />, or null.</summary>
    public static KitPageEntry? Find(string address) => All.FirstOrDefault(page => string.Equals(page.Address, address, StringComparison.Ordinal));

    /// <summary>What a search finds <paramref name="page" /> by beside its name: its address, what it is, and its sections.</summary>
    internal static string Words(KitPageEntry page) => string.Join(' ', page.Headings.Select(static h => h.Text).Prepend(page.Description).Prepend(page.Address));

    /// <summary>The whole page as Markdown, title and all: what the site serves beside it for whoever reads no HTML.</summary>
    public static string Markdown(string address)
    {
        using var file = (Source?.Invoke($"kit/{address}.md") ?? typeof(KitPages).Assembly.GetManifestResourceStream($"kit/{address}.md")) ?? throw new ArgumentException($"The kit has no page {address}.", nameof(address));
        using var text = new StreamReader(file);
        return text.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>The page without its title and the line under it, which its header draws.</summary>
    internal static string Body(string address) => Markdown(address).Split("\n\n", 3) is [_, _, var body] ? body : "";
}
