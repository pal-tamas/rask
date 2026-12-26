using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Globalization;

using static Rask.Markup;

/// <summary>
///     A language alone writes its values as its main country does (#1305): <c>"en"</c> names no currency, and a page
///     configured with it wrote <c>{price:C}</c> as <c>¤19.99</c>.
/// </summary>
[Collection(CultureCollection.Name)]
public partial class FormattingCultureTests : IDisposable
{
    private readonly IDisposable _cultures = RaskCulture.UseInFlow(true);

    public void Dispose()
    {
        _cultures.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData("en", "en-US")]
    [InlineData("hu", "hu-HU")]
    [InlineData("de", "de-DE")]
    [InlineData("en-GB", "en-GB")]
    [InlineData("hu-HU", "hu-HU")]
    [InlineData("", "")]
    public void A_language_alone_is_written_as_its_main_country_and_a_country_as_itself(string configured, string written)
    {
        var culture = CultureInfo.GetCultureInfo(configured);

        var formatting = FormattingCulture.Of(culture);

        Assert.Equal(written, formatting.Name);
    }

    [Theory]
    [InlineData("en", "en-US")]
    [InlineData("hu", "hu-HU")]
    [RestoreCulture]
    public void A_page_in_a_language_alone_writes_its_countrys_currency_and_keeps_the_language(string language, string country)
    {
        var page = new PriceTag();
        page.RenderHandle = new LanguageHandle(CultureInfo.GetCultureInfo(language));

        string html;
        using (LiveRenderContext.Begin(page))
        {
            html = page.ToHtml();
        }

        Assert.Equal($"<p>{19.99m.ToString("C", CultureInfo.GetCultureInfo(country))} {language}</p>", html);
        Assert.DoesNotContain("¤", html, StringComparison.Ordinal);
    }

    [Fact]
    [RestoreCulture]
    public void A_walk_gives_the_thread_back_the_culture_it_borrowed()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.CurrentCulture = german;
        var page = new PriceTag();
        page.RenderHandle = new LanguageHandle(CultureInfo.GetCultureInfo("en"));

        using (LiveRenderContext.Begin(page))
        {
            page.ToHtml();
        }

        Assert.Same(german, CultureInfo.CurrentCulture);
    }

    // The thread's culture is a language alone, the one case a mapping to its country would change: untouched, it
    // writes the generic currency sign. Set here rather than read from the machine, whose culture is en-US on a Mac
    // and the invariant culture on a Linux runner. The sign is not ASCII, so the page carries it HTML-encoded.
    [Fact]
    [RestoreCulture]
    public void An_app_that_names_no_language_renders_in_the_threads_culture_untouched()
    {
        using var off = RaskCulture.UseInFlow(false);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var page = new PriceTag();

        string html;
        using (LiveRenderContext.Begin(page))
        {
            html = page.ToHtml();
        }

        Assert.Equal("<p>&#xA4;19.99 en</p>", html);
    }

    [Fact]
    [RestoreCulture]
    public void A_components_text_language_is_a_culture_of_the_configured_language_and_formats_as_it()
    {
        var page = new LanguageProbe();
        page.RenderHandle = new LanguageHandle(CultureInfo.GetCultureInfo("hu"));

        string html;
        using (LiveRenderContext.Begin(page))
        {
            html = page.ToHtml();
        }

        var grouped = System.Text.Encodings.Web.HtmlEncoder.Default.Encode(1234.5m.ToString("N1", CultureInfo.GetCultureInfo("hu")));
        Assert.Equal($"<p>hu|hu|{grouped}</p>", html);
        Assert.Equal(Rask.Values.Culture.Hu, page.Seen);
    }

    private sealed class LanguageProbe : Component
    {
        public Rask.Values.Culture? Seen { get; private set; }

        protected override Component? Render()
        {
            Seen = UICulture;
            return P[$"{UICulture.Tag}|{UICulture.Info.Name}|{1234.5m.ToString("N1", UICulture)}"];
        }
    }

    private sealed class PriceTag : Component
    {
        protected override Component? Render() => P[$"{19.99m:C} {UICulture.Tag}"];
    }

    private sealed class LanguageHandle(CultureInfo language) : IRenderHandle
    {
        public Task RequestRender() => Task.CompletedTask;

        CultureInfo IRenderHandle.Culture => language;

        CultureInfo IRenderHandle.UICulture => language;

        bool IRenderHandle.HasCulture => true;
    }
}
