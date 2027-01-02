using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Guides;

/// <summary>The text of each page of the docs is cut out of the published page and written beside it, for a reader who moves to it inside the app.</summary>
public sealed class PageTextsTests
{
    private static IEnumerable<string> Addresses => [.. GuideCatalog.All.Select(static guide => SiteAddress.Guide(guide.Slug)), SiteAddress.Docs, ChangelogPage.Address];

    [Fact]
    public async Task Every_page_of_the_docs_has_its_text_and_sections_to_cut_out_and_neither_asks_for_the_app()
    {
        foreach (var address in Addresses)
        {
            var parts = PageTexts.Cut(await SiteDocument.At(address));

            Assert.True(parts is { Text.Length: > 50 }, address);
            Assert.DoesNotContain("<!--text", parts.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task What_is_written_beside_a_page_is_what_the_page_says()
    {
        var root = Directory.CreateTempSubdirectory("rask-texts").FullName;
        try
        {
            var page = await SiteDocument.At("/docs/forms");
            Directory.CreateDirectory(Path.Combine(root, "docs", "forms"));
            await File.WriteAllTextAsync(Path.Combine(root, "docs", "forms", "index.html"), page, TestContext.Current.CancellationToken);

            Assert.Equal(1, PageTexts.WriteAll(root, ["/docs/forms"]));

            var beside = await File.ReadAllTextAsync(Path.Combine(root, "docs", "forms", "article.html"), TestContext.Current.CancellationToken);
            var parts = PageTexts.Cut(page)!;
            Assert.Equal($"{parts.Text}<!--then-->{parts.Sections}", beside);
            Assert.Contains("aria-label=\"On This Page\"", parts.Sections, StringComparison.Ordinal);
            Assert.Contains("data-rask-nav", parts.Sections, StringComparison.Ordinal);
            Assert.Matches("^\\{\"/docs/forms/article\\.html\":\"[0-9a-f]{12}\"\\}$", await File.ReadAllTextAsync(Path.Combine(root, PageTexts.List), TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_text_with_something_in_it_that_only_the_app_answers_fails_the_publish() =>
        Assert.Throws<InvalidOperationException>(() => PageTexts.Cut("<!--text--><button data-rask-on-click=\"h1\">x</button><!--/text--><!--sections--><!--/sections-->"));

    // The script leaves a cache of another name alone without a word, so a new name is noticed here.
    [Fact]
    public async Task The_texts_are_kept_where_the_service_worker_looks()
    {
        var worker = await File.ReadAllTextAsync(Path.Combine(RepoPaths.Root, "src", "Rask.Wasm", "Resources", "rask-offline-cache.ts"), TestContext.Current.CancellationToken);
        var script = await File.ReadAllTextAsync(Path.Combine(RepoPaths.Root, "src", "Rask.Site", "wwwroot", "texts.js"), TestContext.Current.CancellationToken);
        var name = System.Text.RegularExpressions.Regex.Match(worker, "RASK_CACHE = \"([^\"]+)\"").Groups[1].Value;

        Assert.NotEmpty(name);
        Assert.Contains($"const own = \"{name}\";", script, StringComparison.Ordinal);
    }

    // The title and the sentence are in the code, where the app has them without the text: they are to be the text's own.
    [Theory]
    [InlineData("/docs", "docs")]
    [InlineData("/docs/changelog", "changelog")]
    public async Task The_introduction_and_the_changelog_begin_as_their_text_does(string address, string slug)
    {
        var html = System.Net.WebUtility.HtmlDecode(await SiteDocument.At(address));
        var source = (slug is "changelog" ? ChangelogPage.Source() : GuideCatalog.ReadMarkdown(slug)!).Split('\n');

        Assert.Contains($"{source[0][2..]}</h1>", html, StringComparison.Ordinal);
        if (source[2].StartsWith("The commits are not at hand", StringComparison.Ordinal))
        {
            return; // A build without git has a sentence that says so.
        }

        Assert.Contains($"{Words(source[2])}</p>", html, StringComparison.Ordinal);
    }

    private static string Words(string markdown) =>
        System.Text.RegularExpressions.Regex.Replace(markdown, @"\[([^\]]+)\]\([^)]+\)|\*\*|`", "$1");
}
