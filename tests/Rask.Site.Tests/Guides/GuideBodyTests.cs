using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Guides;

/// <summary>A guide is drawn in the docs' frame: one title, its code in open panes with a button that copies it, its sections beside it, and its Markdown a press away.</summary>
public sealed class GuideBodyTests
{
    [Fact]
    public async Task A_guide_has_one_title_and_its_code_in_panes_with_a_copy_button()
    {
        var html = await SiteDocument.At("/docs/forms");

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<h1[ >]"));
        Assert.Contains("data-slot=\"code\"", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-copy", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"On This Page\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Code_is_coloured_from_what_was_made_when_the_docs_were_generated_and_not_by_a_highlighter()
    {
        await AssertColouredFromTheGeneratedFileAsync();
    }

    // The same, after the Code Block page (whose previews draw with the recipe's ColorCode) was drawn in this process: what a guide's code says does not depend on who ran before.
    [Fact]
    public async Task A_guides_colours_are_the_generated_ones_also_after_the_code_block_page_was_drawn()
    {
        _ = await SiteDocument.At("/docs/components/code-block");

        await AssertColouredFromTheGeneratedFileAsync();
    }

    private static async Task AssertColouredFromTheGeneratedFileAsync()
    {
        var html = await SiteDocument.At("/docs/forms");
        var block = System.Text.RegularExpressions.Regex.Match(global::Rask.Site.Features.GuideCatalog.ReadMarkdown("forms")!, "```csharp\n(?<code>.*?)\n```", System.Text.RegularExpressions.RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Groups["code"].Value;

        // The colours on the page are those of the generated file (colours.txt), which the lookup reads...
        Assert.True(global::Rask.Site.Kit.Coloured.Has(block, "csharp"), "colours.txt holds no colours for the guide's first block: dotnet run scripts/docs.cs");
        var expected = global::Rask.Site.Kit.Coloured.Spans(block, "csharp");
        Assert.StartsWith("<span class=\"k\">", expected, StringComparison.Ordinal);
        Assert.Contains(expected[..expected.IndexOf('\n', StringComparison.Ordinal)].Replace("<wbr>", string.Empty, StringComparison.Ordinal), html.Replace("<wbr>", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);

        // ...and not those a highlighter at run time gives, whose classes are long words and whose colours are written in the class.
        Assert.DoesNotContain("class=\"keyword\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("text-[#cf222e]", html, StringComparison.Ordinal);

        // Nothing that draws a guide is made of the highlighter's types.
        var drawing = new[] { typeof(global::Rask.Site.Kit.DocBody), typeof(global::Rask.Site.Kit.CodePane), typeof(global::Rask.Site.Kit.DocBody).Assembly.GetType("Rask.Site.Kit.Coloured")!, typeof(global::Rask.Site.Kit.DocBody).Assembly.GetType("Rask.Site.Kit.CodeLines")! };
        var members = drawing.SelectMany(static type => type.GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
            .SelectMany(static member => member switch
            {
                System.Reflection.MethodBase method => method.GetParameters().Select(static p => p.ParameterType).Append((method as System.Reflection.MethodInfo)?.ReturnType ?? typeof(void)),
                System.Reflection.FieldInfo field => [field.FieldType],
                System.Reflection.PropertyInfo property => [property.PropertyType],
                _ => [],
            });
        Assert.DoesNotContain(members, static type => string.Equals(type.Assembly.GetName().Name, "ColorCode.Core", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_guide_offers_its_own_markdown_to_copy()
    {
        var html = await SiteDocument.At("/docs/forms");

        Assert.Contains("data-copy-page=\"/docs/forms.md\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_introduction_too_offers_its_markdown_to_copy_and_has_it()
    {
        var html = await SiteDocument.At("/docs");

        Assert.Contains("data-copy-page=\"/docs.md\"", html, StringComparison.Ordinal);
        Assert.Contains("# Introduction", global::Rask.Site.Features.GuidesIndexPage.MarkdownTwin(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_page_stands_under_the_bar_with_the_menu_and_the_search()
    {
        foreach (var path in new[] { "/docs", "/docs/forms", "/docs/components/dialog" })
        {
            var html = await SiteDocument.At(path);

            Assert.Contains("id=\"site-menu\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"site-search\"", html, StringComparison.Ordinal);
            Assert.Contains("data-menu-toggle", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Every_guide_has_each_heading_id_once_and_every_section_link_leads_to_one()
    {
        var wrong = new List<string>();
        foreach (var guide in global::Rask.Site.Features.GuideCatalog.All)
        {
            var html = await SiteDocument.At("/docs/" + guide.Slug);
            var ids = System.Text.RegularExpressions.Regex.Matches(html, "<h[1-6] id=\"([^\"]+)\"").Select(static m => m.Groups[1].Value).ToList();
            wrong.AddRange(ids.GroupBy(static id => id, StringComparer.Ordinal).Where(static g => g.Count() > 1).Select(g => $"{guide.Slug}: #{g.Key} twice"));
            var toc = html[(html.IndexOf("aria-label=\"On This Page\"", StringComparison.Ordinal) is var at and >= 0 ? at : html.Length)..];
            wrong.AddRange(System.Text.RegularExpressions.Regex.Matches(toc, "href=\"[^\"#]*#([^\"]+)\"").Select(static m => m.Groups[1].Value)
                .Where(id => !ids.Contains(id, StringComparer.Ordinal)).Select(id => $"{guide.Slug}: the section list leads to #{id}, which is not there"));
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
    }

    [Fact]
    public async Task The_introductions_commands_are_coloured_with_a_copy_button_and_copy_without_the_prompt()
    {
        var html = await SiteDocument.At("/docs");

        Assert.Contains("data-slot=\"code\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"relative overflow-hidden bg-muted/40 text-sm rounded-xl border prompt\"", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-copy", html, StringComparison.Ordinal);
        Assert.Contains(" new MyApp", html, StringComparison.Ordinal);
        Assert.DoesNotContain("$ rask new", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"k\">rask</span>", html, StringComparison.Ordinal);
    }
}
