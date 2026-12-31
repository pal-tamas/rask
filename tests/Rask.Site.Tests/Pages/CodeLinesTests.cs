using System.Net;
using System.Text.RegularExpressions;
using Rask.Site.Kit;

namespace Rask.Site.Tests.Pages;

/// <summary>Code in its pane: where a line too long for a phone goes on in the next, and that what is copied is the code.</summary>
public sealed class CodeLinesTests
{
    [Fact]
    public void A_long_line_may_break_after_a_bracket_or_a_comma_and_before_a_member_and_nowhere_in_a_name()
    {
        var html = CodeLines.Of("Ui.Button.Aria(\"label\", \"Submit\")[Save]", "csharp");

        var breaks = WebUtility.HtmlDecode(Regex.Replace(html.Replace("<wbr>", "|", StringComparison.Ordinal), "<[^>]*>", "")).TrimEnd();

        Assert.Equal("Ui|.Button|.Aria(|\"label\",| \"Submit\")[|Save]", breaks);
    }

    [Theory]
    [InlineData("    var x = items.Select(static i => i.Name).ToList(); // a, b.c")]
    [InlineData("dotnet add package Rask.Ui --version 1.0.0")]
    public void What_is_copied_is_the_code_as_it_was_written(string code)
    {
        var html = CodeLines.Of("first\n" + code, "csharp");

        var text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", ""));

        Assert.Equal("first\n" + code, text.TrimEnd());
    }
}
