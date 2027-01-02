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
            var parts = PageTexts.Cut(address, await SiteDocument.At(address));

            Assert.True(parts.Text.Length > 50, address);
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
            var parts = PageTexts.Cut("/docs/forms", page);
            Assert.Equal($"{parts.Text}<!--sections-->{parts.Sections}", beside);
            Assert.Contains("aria-label=\"On This Page\"", parts.Sections, StringComparison.Ordinal);
            Assert.Contains("data-rask-nav", parts.Sections, StringComparison.Ordinal);
            Assert.Matches("^\\{\"/docs/forms/article\\.html\":\"[0-9a-f]{12}\"\\}$", await File.ReadAllTextAsync(Path.Combine(root, PageTexts.List), TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("<div id=\"text-docs-x\"><button data-rask-on-click=\"h1\">x</button></div><div id=\"sections-text-docs-x\"></div>")]
    [InlineData("<div id=\"text-docs-x\">a</div>")]
    [InlineData("<p>nothing</p>")]
    public void A_text_that_asks_for_the_app_or_is_not_there_fails_the_publish(string page) =>
        Assert.Throws<InvalidOperationException>(() => PageTexts.Cut("/docs/x", page));

    private const string Drawn = "/docs/components/drawn";

    // Two pieces and the code of the example between them, whose live part has a handler, which is the app's to draw.
    private static string PageInPieces(string first = "<p>first</p>") => $"""
        <main><div data-rask-opaque="" id="{Drawn}~0">{first}</div><div class="box"><button data-rask-on-click="h1">live</button><div id="{Drawn}~c0"><div>code</div></div></div><div id="{Drawn}~1"><p>second</p></div></main>
        <aside><div id="{PageTexts.SectionsId(Drawn)}"><p>sections</p></div></aside>
        """;

    private static readonly KeyValuePair<string, string>[] Pieces = [new("0", "<p>first</p>"), new("c0", "<div>code</div>"), new("1", "<p>second</p>")];

    [Fact]
    public void A_page_in_pieces_is_cut_into_them_in_reading_order_without_what_is_live_between_them()
    {
        var cut = PageTexts.CutPieces(Drawn, PageInPieces())!;

        Assert.Equal(Pieces, cut.Pieces);
        Assert.Equal("<p>sections</p>", cut.Sections);
    }

    [Fact]
    public async Task Its_pieces_are_written_beside_it_and_come_back_as_they_were()
    {
        var root = Directory.CreateTempSubdirectory("rask-pieces").FullName;
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root, "docs", "components", "drawn")).FullName;
            await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), PageInPieces(), TestContext.Current.CancellationToken);
            PageTexts.WriteAll(root, [Drawn]);
            var file = await File.ReadAllTextAsync(Path.Combine(folder, "pieces.html"), TestContext.Current.CancellationToken);
            var asked = "";

            var fetched = await PageTexts.FetchPieces(address => Task.FromResult((asked = address, file).file), Drawn);

            Assert.Equal($"{Drawn}/pieces.html", asked);
            Assert.Equal(Pieces, fetched.Pieces);
            Assert.Equal("<p>sections</p>", fetched.Sections);
            Assert.Same(fetched, PageTexts.FindPieces(Drawn));
            Assert.Contains($"\"{Drawn}/pieces.html\":", await File.ReadAllTextAsync(Path.Combine(root, PageTexts.List), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("<div id=\"/docs/components/drawn~9\">in another</div>")]
    [InlineData("<div>never closed")]
    [InlineData("<b data-rask-on-click=\"h1\">a</b>")]
    [InlineData("a</div><div id=\"/docs/components/drawn~0\">twice")]
    public void A_piece_in_another_never_closed_with_a_handler_or_twice_fails_the_publish(string first) =>
        Assert.Throws<InvalidOperationException>(() => PageTexts.CutPieces(Drawn, PageInPieces(first)));

    // Drawn by the app itself, as the publish does.
    [Fact]
    public void A_page_with_live_examples_says_where_its_pieces_stand()
    {
        var html = Rendered.Render(new LiveExamplePage(), TestServices.Default()).Html;

        var cut = PageTexts.CutPieces(Drawn, html)!;
        Assert.Equal(Pieces, cut.Pieces);
        Assert.Contains($"href=\"{Drawn}/#usage\"", cut.Sections, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--", html, StringComparison.Ordinal);
    }

    // The page writes its pieces and hands them on, and they are mounted then; what draws them waits for their text.
    [Fact]
    public async Task A_piece_written_before_its_text_has_come_says_it_once_it_is_drawn()
    {
        const string address = "/docs/components/late";
        var page = Rendered.Render(new HeldPiecePage { Address = address }, TestServices.Default());
        Assert.DoesNotContain($"{address}~0", page.Html, StringComparison.Ordinal);

        await page.Click("come");

        Assert.Contains("<p>come</p>", page.Html, StringComparison.Ordinal);
    }

    // Its text is in the page already, where the app's frames leave it alone.
    [Fact]
    public async Task A_piece_that_stands_in_the_page_is_empty_in_every_frame_though_its_text_is_known_later()
    {
        const string address = "/docs/components/stands";
        var page = Rendered.Render(new HeldPiecePage { Address = address, Stands = true }, TestServices.Default());

        await page.Click("come");

        Assert.Contains($"{address}~0", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<p>come</p>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_guide_is_in_no_pieces() => Assert.Null(PageTexts.CutPieces("/docs/forms", await SiteDocument.At("/docs/forms")));

    // A host's page for an address it does not know, or an app that got another version's file.
    [Fact]
    public async Task A_file_that_is_no_text_of_a_page_is_refused()
    {
        await Assert.ThrowsAsync<IOException>(() => PageTexts.Fetch(static _ => Task.FromResult("<html>"), "/docs/none"));
        await Assert.ThrowsAsync<IOException>(() => PageTexts.FetchPieces(static _ => Task.FromResult("<html>"), "/docs/none"));
        Assert.Null(PageTexts.Find("/docs/none"));
    }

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
