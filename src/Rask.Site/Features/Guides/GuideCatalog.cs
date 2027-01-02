using System.Collections.Immutable;

namespace Rask.Site.Features;

public static class GuideCatalog
{
    /// <summary>The groups in the order the one page that names them says, and then any other by the alphabet.</summary>
    public static IReadOnlyList<string> GroupOrder { get; } =
        [.. CodePages.GroupOrder, .. CodePages.All.Select(static page => page.Guide.Group).Distinct(StringComparer.Ordinal).Except(CodePages.GroupOrder, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>Every guide, as the comments of the code name them: by group, and in its group by the place its page asks for.</summary>
    public static readonly ImmutableArray<GuideEntry> All =
        [.. CodePages.All.OrderBy(static page => page.Order).Select(static page => page.Guide).OrderBy(static guide => IndexOfGroup(guide.Group))];

    private static int IndexOfGroup(string group) => GroupOrder.ToList().IndexOf(group);

    /// <summary>The guides in reading order: by group, then as each group lists them.</summary>
    public static IReadOnlyList<GuideEntry> ReadingOrder() =>
        All;

    /// <summary>The catalog entry for a slug, or <c>null</c> when no guide has that name.</summary>
    /// <remarks>
    ///     A guide's head is built from the whole entry — its search title, its description, its group — so
    ///     the page asks for the entry once rather than for each field by slug. An unknown slug is not in the
    ///     sitemap and is not prerendered, so it only ever reaches a visitor who typed it.
    /// </remarks>
    public static GuideEntry? Find(string slug) =>
        All.FirstOrDefault(g => string.Equals(g.Slug, slug, StringComparison.Ordinal));

    public static string TitleFor(string slug) => Find(slug)?.Title ?? slug;

    // The doc's path under docs/, for the "edit on GitHub" link. Subfolder guides carry it explicitly
    // (the slug is only the bare leaf); top-level guides default to "{slug}.md".
    public static string SourcePath(string slug)
    {
        return Find(slug)?.Source ?? $"{slug}.md";
    }

    /// <summary>The file a guide is written in, from the repository's root: a type's, or a doc's.</summary>
    public static string RepositoryPath(string slug) => Find(slug)?.CodeFile ?? "docs/" + SourcePath(slug);

    // Reads the verbatim markdown for a guide. Every docs/**/*.md is embedded as raskdoc/{leaf}.md (see
    // the EmbeddedResource glob in Rask.Site.csproj) and every page of the code as raskdoc/{address}.md
    // (DocPages.targets), so the slug — the bare leaf — is the key.
    // Returns null for an unknown slug, so GuidePage can render a not-found state instead of a blank page.
    public static string? ReadMarkdown(string slug)
    {
        var asm = typeof(GuideCatalog).Assembly;
        using var stream = asm.GetManifestResourceStream($"raskdoc/{slug}.md");
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
