using System.Text.RegularExpressions;
using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Guides;

/// <summary>
///     <c>/llms.txt</c>, <c>/llms-full.txt</c> and the per-guide Markdown twins say what the site says, and
///     every link in them resolves off the repository.
/// </summary>
public sealed partial class LlmsTextTests
{
    [Fact]
    public void The_index_names_every_guide_by_its_twin_and_its_description()
    {
        var index = LlmsText.Index();

        // The one element the convention requires, then the summary blockquote a tool shows first.
        Assert.StartsWith($"# {SiteIdentity.Name}\n\n> {SiteIdentity.Description}\n", index, StringComparison.Ordinal);

        foreach (var guide in GuideCatalog.All)
        {
            Assert.Contains(
                $"- [{guide.Title}]({LlmsText.MarkdownUrl(guide.Slug)}): {guide.Description}\n",
                index,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_index_states_the_one_way_an_app_is_written_before_any_guide()
    {
        var index = LlmsText.Index();

        var style = index.IndexOf("Write Rask apps in one style.", StringComparison.Ordinal);
        var firstGuide = index.IndexOf("\n## ", StringComparison.Ordinal);

        Assert.True(style > 0 && style < firstGuide, "the style paragraph is missing, or comes after the guides");
        Assert.Contains("Ui.Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))", index, StringComparison.Ordinal);
        Assert.Contains("TestDatabase.Start()", index, StringComparison.Ordinal);
    }

    /// <summary>The repository's own <c>llms.txt</c> is the site's index. <c>RASK_UPDATE_GOLDEN=1</c> writes it anew.</summary>
    [Fact]
    public void The_repository_holds_the_index_the_site_publishes()
    {
        var file = Path.Combine(RepoPaths.Root, "llms.txt");
        if (Environment.GetEnvironmentVariable("RASK_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(file, LlmsText.Index());
        }

        Assert.True(
            string.Equals(LlmsText.Index(), File.ReadAllText(file).ReplaceLineEndings("\n"), StringComparison.Ordinal),
            "llms.txt is not what the pages say now. Write it anew: RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.Site.Tests --filter "
            + "FullyQualifiedName~The_repository_holds_the_index");
    }

    [Fact]
    public void Links_in_a_top_level_doc_leave_the_repository_for_the_places_they_point_at()
    {
        var twin = LlmsText.Twin(
            "See [routing](routing.md#route-parameters), [the readme](../README.md), [the index](README.md), "
            + "[the tests](../tests/Rask.Tests \"the suite\"), [the kit](/docs/ui/actions) and "
            + "[elsewhere](https://example.com/x.md).\n"
            + "\n[ref]: testing.md#behaviors\n",
            "sqlite.md");

        // A guide becomes its page on the site — fragment kept, slash on, so it is the canonical URL.
        Assert.Contains("](https://rask.sh/docs/routing/#route-parameters)", twin, StringComparison.Ordinal);

        // Anything that is not a guide is a file in the repository, where it lives — Markdown or not, with
        // its title kept.
        Assert.Contains("](https://github.com/pal-tamas/rask/blob/main/README.md)", twin, StringComparison.Ordinal);
        Assert.Contains("](https://github.com/pal-tamas/rask/blob/main/docs/README.md)", twin, StringComparison.Ordinal);
        Assert.Contains(
            "](https://github.com/pal-tamas/rask/blob/main/tests/Rask.Tests \"the suite\")",
            twin,
            StringComparison.Ordinal);

        // A site-rooted path gains the site, since llms-full.txt is read out of context.
        Assert.Contains("](https://rask.sh/docs/ui/actions)", twin, StringComparison.Ordinal);

        // Absolute links are the author's and stay as written; reference definitions are links too.
        Assert.Contains("](https://example.com/x.md)", twin, StringComparison.Ordinal);
        Assert.Contains("[ref]: https://rask.sh/docs/testing/#behaviors", twin, StringComparison.Ordinal);
    }

    [Fact]
    public void Links_in_a_nested_doc_resolve_against_its_own_folder()
    {
        var twin = LlmsText.Twin(
            "[the table](../browser-apis.md), [a sibling](notes.md) and [a benchmark](../../tests/Bench/sqlite.md)\n",
            "apis/geolocation.md");

        // Climbing a directory to reach a guide still reaches the guide.
        Assert.Contains("](https://rask.sh/docs/browser-apis/)", twin, StringComparison.Ordinal);

        // A sibling is a sibling — docs/apis/notes.md, not docs/notes.md.
        Assert.Contains("](https://github.com/pal-tamas/rask/blob/main/docs/apis/notes.md)", twin, StringComparison.Ordinal);

        // Where a link lands decides, not its file name: a benchmark's sqlite.md is not the SQLite guide.
        Assert.Contains("](https://github.com/pal-tamas/rask/blob/main/tests/Bench/sqlite.md)", twin, StringComparison.Ordinal);
    }

    [Fact]
    public void Code_is_left_exactly_as_written()
    {
        // A fence or a code span showing Markdown or C# is showing TEXT. Rewriting a link inside it — or
        // mistaking `handlers[0](context)` for one — changes the example.
        const string Fenced = "```md\n[routing](routing.md)\n<!-- demo:counter -->\n```\n";

        Assert.Equal(Fenced, LlmsText.Twin(Fenced, "cqrs.md"));

        var inline = LlmsText.Twin("Call `handlers[0](context)`, then read [the CLI](cli.md).\n", "cqrs.md");

        Assert.Contains("`handlers[0](context)`", inline, StringComparison.Ordinal);
        Assert.Contains("[the CLI](https://rask.sh/docs/cli/)", inline, StringComparison.Ordinal);
    }

    [Fact]
    public void A_demo_marker_line_is_dropped()
    {
        var twin = LlmsText.Twin("Before.\n\n<!-- demo:binding-typed -->\n\nAfter.\n", "forms.md");

        Assert.DoesNotContain("demo:", twin, StringComparison.Ordinal);
        Assert.Contains("Before.", twin, StringComparison.Ordinal);
        Assert.Contains("After.", twin, StringComparison.Ordinal);
    }

    [Fact]
    public void No_published_twin_keeps_a_link_that_only_resolves_in_the_repository()
    {
        // Over the real docs rather than a sample, because the docs are where the link shapes nobody thought
        // of live. It checked ".md" targets only, and so could not see ../tests/Rask.Tests and a dozen
        // links like it — served from /docs/, every one of them 404s. Any relative or site-rooted link
        // left in prose is a failure; code is exempt, for the reason the twin leaves it alone.
        var leftovers = new List<string>();
        foreach (var guide in GuideCatalog.All)
        {
            var twin = LlmsText.Twin(GuideCatalog.ReadMarkdown(guide.Slug)!, GuideCatalog.SourcePath(guide.Slug));
            foreach (var prose in Prose(twin))
            {
                foreach (Match match in UnresolvedLink().Matches(prose))
                {
                    leftovers.Add($"{guide.Slug}: {match.Value}");
                }
            }
        }

        Assert.True(leftovers.Count == 0, "links that do not resolve off the repository: " + string.Join("; ", leftovers.Take(10)));
    }

    [Fact]
    public void The_full_file_carries_every_guide_with_its_source()
    {
        var full = LlmsText.Full();

        foreach (var guide in GuideCatalog.All)
        {
            Assert.Contains($"\nSource: {LlmsText.PageUrl(guide.Slug)}\n", full, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WriteAll_puts_each_twin_at_its_page_address_plus_md()
    {
        var root = Path.Combine(Path.GetTempPath(), "rask-llms-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        try
        {
            var written = LlmsText.WriteAll(root);

            Assert.Equal(1 + GuideCatalog.All.Length + global::Rask.Site.Kit.KitPages.All.Count, written);
            Assert.True(File.Exists(Path.Combine(root, "docs.md")));
            Assert.Equal(LlmsText.Index(), File.ReadAllText(Path.Combine(root, "llms.txt")));
            Assert.True(File.Exists(Path.Combine(root, "llms-full.txt")));

            // /docs/outbox/ is the page; /docs/outbox.md is the twin beside its directory.
            Assert.Equal("/docs/outbox.md", LlmsText.MarkdownPath("outbox"));
            Assert.True(File.Exists(Path.Combine(root, "docs", "outbox.md")));
            Assert.True(File.Exists(Path.Combine(root, "docs", "components", "button.md")));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { /* best effort */ }
        }
    }

    /// <summary>The prose of a Markdown document: outside fences, and outside inline code spans.</summary>
    private static IEnumerable<string> Prose(string markdown)
    {
        var fenced = false;
        foreach (var line in markdown.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }

            if (fenced)
            {
                continue;
            }

            var parts = line.Split('`');
            for (var i = 0; i < parts.Length; i += 2)
            {
                yield return parts[i];
            }
        }
    }

    // ](target) where target has no scheme and is not a bare fragment — relative or rooted, either way a path
    // that means nothing to a reader holding only this file.
    [GeneratedRegex(@"\]\((?![a-zA-Z][a-zA-Z0-9+.-]*:|#)[^)\s]+(\s+""[^""]*"")?\)")]
    private static partial Regex UnresolvedLink();
}
