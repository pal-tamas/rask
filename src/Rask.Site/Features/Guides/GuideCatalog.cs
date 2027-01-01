using System.Collections.Immutable;

namespace Rask.Site.Features;

public static class GuideCatalog
{
    /// <summary>The groups, as the sidebar lists them.</summary>
    public static readonly string[] GroupOrder =
        ["Start here", "Tutorial", "Data", "Auth", "Backend services", "Realtime", "Frontend", "Forms",
         "Languages", "Command line", "Deploy & operate", "Testing", "Browser & devices", "Advanced"];

    /// <summary>Every guide, in reading order: the ones of <c>docs/</c>, named here, and the ones written in the comments of <c>src/</c>, which name themselves.</summary>
    public static readonly ImmutableArray<GuideEntry> All = WithPagesOfCode(
    [
        new("ui-kit", "UI kit", "The components the framework's own surfaces are drawn with.", "Frontend")
        {
            SearchTitle = "Flux UI components as typed C# components",
            Description = "Flux UI's components as typed C# components, no npm or Tailwind config: accessible menus, modals, a sortable paged table, a sidebar layout, dark mode.",
        },
    ]);

    /// <summary>The guides in reading order: by group, then as each group lists them.</summary>
    public static IReadOnlyList<GuideEntry> ReadingOrder() =>
        [.. All.OrderBy(static guide => Array.IndexOf(GroupOrder, guide.Group))];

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

    // Group by group, each page of the code at the place it asks for, then the ones of docs/.
    private static ImmutableArray<GuideEntry> WithPagesOfCode(GuideEntry[] guides) =>
    [
        .. CodePages.All.OrderBy(static page => page.Order).Select(static page => page.Guide)
            .Concat(guides)
            .OrderBy(static guide => Array.IndexOf(GroupOrder, guide.Group)),
    ];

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
