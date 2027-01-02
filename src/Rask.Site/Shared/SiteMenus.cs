using Rask.Site.Features;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site;

/// <summary>The documentation's menu and the search's index, made from the pages that exist: the guides by their groups, then the kit's pages by theirs. Nothing is listed by hand.</summary>
internal static class SiteMenus
{
    /// <summary>The groups, in reading order: what holds for the whole kit, the guides by their groups, then the components and the charts.</summary>
    internal static IReadOnlyList<SiteMenuGroup> Groups()
    {
        var groups = new List<SiteMenuGroup>();
        foreach (var group in GuideCatalog.ReadingOrder().GroupBy(static guide => guide.Group, StringComparer.Ordinal))
        {
            var links = group.Select(static guide => new SiteLink(guide.Title, SiteAddress.Guide(guide.Slug)));
            groups.Add(new SiteMenuGroup(group.Key, [.. groups.Count == 0 ? links.Prepend(new SiteLink("Introduction", SiteAddress.Docs)).Append(new SiteLink("Changelog", ChangelogPage.Address)) : links]));
        }

        var theming = KitPages.All.Where(static page => !page.IsComponent && !IsChart(page)).Select(Link).ToList();
        groups.Add(new SiteMenuGroup("Theming", theming));
        groups.Add(new SiteMenuGroup("Components", [.. KitPages.All.Where(static page => page.IsComponent).Select(Link)]));
        groups.Add(new SiteMenuGroup("Charts", [.. KitPages.All.Where(IsChart).Select(Link)]));
        return groups;
    }

    /// <summary>The search's file: every page's name, group and address, the address under the site's base, as <c>[{"n":…,"g":…,"a":…}]</c>.</summary>
    internal static string SearchIndex()
    {
        using var stream = new MemoryStream();
        using (var json = new System.Text.Json.Utf8JsonWriter(stream))
        {
            json.WriteStartArray();
            foreach (var group in Groups())
            {
                foreach (var link in group.Links)
                {
                    json.WriteStartObject();
                    json.WriteString("n", link.Name);
                    json.WriteString("g", group.Title);
                    json.WriteString("a", SiteAddress.Link(link.Address).Path);
                    json.WriteEndObject();
                }
            }

            json.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes <see cref="SiteAddress.SearchIndex" /> under <paramref name="root" />.</summary>
    internal static void WriteSearchIndex(string root) =>
        File.WriteAllText(Path.Combine(root, SiteAddress.SearchIndex.TrimStart('/')), SearchIndex());

    /// <summary>The part of the site an address belongs to, for the bar: <see cref="SiteAddress.Charts" />, <see cref="SiteAddress.Components" /> or <see cref="SiteAddress.Docs" />.</summary>
    internal static string Section(string path)
    {
        if (KitPages.All.FirstOrDefault(page => string.Equals(SiteAddress.Components + "/" + page.Address, path, StringComparison.Ordinal)) is { } at && IsChart(at))
        {
            return SiteAddress.Charts;
        }

        return path.StartsWith(SiteAddress.Components, StringComparison.Ordinal) ? SiteAddress.Components : SiteAddress.Docs;
    }

    private static bool IsChart(KitPageEntry page) => string.Equals(page.Group, "Charts", StringComparison.Ordinal);

    private static SiteLink Link(KitPageEntry page) => new(page.Title, SiteAddress.Components + "/" + page.Address);
}
