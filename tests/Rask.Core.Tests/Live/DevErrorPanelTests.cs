using Rask.Hosting.Shared;

namespace Rask.Core.Tests.Live;

/// <summary>
///     The development error panel's markup (<see cref="DevErrorPanel" />), the one source both the payload's
///     <c>devError</c> and <c>rask dev</c>'s build status carry. What is pinned is what would fail silently or
///     dangerously: an app string reaching the browser as markup, a link built for a path that names no file here,
///     or a link that opens the wrong one.
/// </summary>
public sealed class DevErrorPanelTests
{
    [Theory]
    [InlineData("handler", "Unhandled exception in an event handler")]
    [InlineData("lifecycle", "Unhandled exception in an async lifecycle hook")]
    [InlineData("build", "Build failed")]
    [InlineData("something-else", "Unhandled exception")]
    public void The_heading_says_where_to_look_for_each_kind(string kind, string heading)
    {
        var html = DevErrorPanel.Html(kind, "T", "M", "D");

        Assert.Contains("<span class=\"rask-deverr__kind\">" + heading + "</span>", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-dev-error=\"" + kind + "\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_panel_is_kept_out_of_the_morph_and_arrives_with_its_stack_collapsed()
    {
        var html = DevErrorPanel.Html("handler", "InvalidOperationException", "boom", "at Save()");

        Assert.StartsWith("<div class=\"rask-deverr\" data-rask-managed data-rask-dev-error=\"handler\" role=\"alert\">", html, StringComparison.Ordinal);
        Assert.Contains("<p class=\"rask-deverr__title\">InvalidOperationException</p>", html, StringComparison.Ordinal);
        Assert.Contains("<p class=\"rask-deverr__msg\">boom</p>", html, StringComparison.Ordinal);
        Assert.Contains("<pre class=\"rask-deverr__detail\" hidden>\nat Save()</pre>", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-dev-error-stack>Stack</button>", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-dev-error-dismiss>Dismiss</button>", html, StringComparison.Ordinal);
        Assert.Contains("<style>.rask-deverr{position:fixed;", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hostile_message_title_and_stack_reach_the_browser_as_text_never_as_markup()
    {
        // An exception message can carry anything a user typed, and the browser parses this markup.
        const string Hostile = "<img src=x onerror=alert(1)>";

        var html = DevErrorPanel.Html("handler", Hostile, "Bad name \"" + Hostile + "\" & more", Hostile);

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("<p class=\"rask-deverr__title\">&lt;img src=x onerror=alert(1)&gt;</p>", html, StringComparison.Ordinal);
        Assert.Contains("Bad name &quot;&lt;img src=x onerror=alert(1)&gt;&quot; &amp; more", html, StringComparison.Ordinal);
        Assert.Contains("hidden>\n&lt;img src=x onerror=alert(1)&gt;</pre>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_linked_path_carrying_markup_is_encoded_in_both_the_href_and_the_label()
    {
        var html = DevErrorPanel.Html("handler", "T", "M", "   at A.B() in /tmp/\"><img src=x>.cs:line 1");

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("href=\"vscode://file/tmp/%22%3E%3Cimg%20src=x%3E.cs:1\"", html, StringComparison.Ordinal);
        Assert.Contains(">/tmp/&quot;&gt;&lt;img src=x&gt;.cs:line 1</a>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("   at Shop.Cart.Add() in /Users/me/Shop/Features/Cart.cs:line 42", "   at Shop.Cart.Add() in ", "vscode://file/Users/me/Shop/Features/Cart.cs:42", "/Users/me/Shop/Features/Cart.cs:line 42")]
    [InlineData(@"   at Shop.Cart.Add() in C:\src\Shop\Features\Cart.cs:line 7", "   at Shop.Cart.Add() in ", "vscode://file/C:/src/Shop/Features/Cart.cs:7", @"C:\src\Shop\Features\Cart.cs:line 7")]
    public void A_dotnet_frame_with_an_absolute_path_opens_vscode_at_the_line(string line, string lead, string href, string label)
    {
        var html = DevErrorPanel.Html("handler", "T", "M", line);

        Assert.Contains(
            "hidden>\n" + lead + "<a class=\"rask-deverr__src\" href=\"" + href + "\" title=\"Open in VS Code\">" + label + "</a></pre>",
            html,
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_msbuild_error_with_an_absolute_path_opens_vscode_at_the_line_and_column()
    {
        const string Line = "/Users/me/Shop/Features/Cart.cs(31,13): error CS0103: The name 'titel' does not exist";

        var html = DevErrorPanel.Html("build", "1 build error", Line, Line);

        Assert.Contains(
            "hidden>\n<a class=\"rask-deverr__src\" href=\"vscode://file/Users/me/Shop/Features/Cart.cs:31:13\" title=\"Open in VS Code\">"
            + "/Users/me/Shop/Features/Cart.cs(31,13)</a>: error CS0103: The name &#39;titel&#39; does not exist</pre>",
            html,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("   at Shop.Cart.Add() in Features/Cart.cs:line 42")]                       // relative: no root to open it against
    [InlineData("Features/Products/ProductPage.cs(31,13): error CS0103: x")]               // relative MSBuild path
    [InlineData("   at Rask.Core.Component.Render()")]                                      // no file at all
    [InlineData("   at Rask.Core.Component.Render() in /_/src/Rask.Core/Component.cs:line 12")] // a Release pdb's deterministic path
    [InlineData("/_/src/Rask.Core/Component.cs(12,3): error CS0103: x")]                   // the same, as a compiler error
    public void A_line_naming_no_file_on_this_machine_stays_text(string line)
    {
        var html = DevErrorPanel.Html("handler", "T", "M", line);

        Assert.DoesNotContain("<a ", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_line_of_the_detail_carries_its_own_link()
    {
        const string Detail = "System.Exception: boom\n   at A.B() in /src/A.cs:line 3\n   at C.D() in /src/C.cs:line 9";

        var html = DevErrorPanel.Html("handler", "T", "M", Detail);

        Assert.Contains("vscode://file/src/A.cs:3", html, StringComparison.Ordinal);
        Assert.Contains("vscode://file/src/C.cs:9", html, StringComparison.Ordinal);
        Assert.Contains("hidden>\nSystem.Exception: boom\n   at A.B() in <a ", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/Users/me/C# app/What?.cs", "3", null, "vscode://file/Users/me/C%23%20app/What%3F.cs:3")]
    [InlineData(@"C:\src\App\A.cs", "12", "5", "vscode://file/C:/src/App/A.cs:12:5")]
    [InlineData("/Users/me/Árvíztűrő/A.cs", "1", null, "vscode://file/Users/me/%C3%81rv%C3%ADzt%C5%B1r%C5%91/A.cs:1")]
    [InlineData("/a/100%;b,c@d&e=f+g$h-_.!~*'(i).cs", "1", null, "vscode://file/a/100%25;b,c@d&e=f+g$h-_.!~*'(i).cs:1")]
    public void The_editor_href_escapes_what_would_end_the_path_early(string path, string line, string? column, string href)
    {
        var made = DevErrorPanel.EditorHref(path, line, column);

        Assert.Equal(href, made);
    }
}
