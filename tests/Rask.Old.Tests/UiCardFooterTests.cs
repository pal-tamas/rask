using System.Text.RegularExpressions;
using Rask.Core;

namespace Rask.OldTests;

/// <summary>A card's footer is spaced and set apart as the card's body is, and by the card's size.</summary>
public sealed partial class UiCardFooterTests
{
    [Theory]
    [InlineData(Ui.CardBodyVariant.Seamless, Ui.CardSize.Md, "[:where(&)]:pt-6")]
    [InlineData(Ui.CardBodyVariant.Seamless, Ui.CardSize.Xs, "[:where(&)]:pt-4")]
    [InlineData(Ui.CardBodyVariant.Inset, Ui.CardSize.Xs, "px-3 [:where(&)]:pt-3 [:where(&)]:pb-2")]
    [InlineData(Ui.CardBodyVariant.Inset, Ui.CardSize.Sm, "px-3 [:where(&)]:pt-4 [:where(&)]:pb-3")]
    [InlineData(Ui.CardBodyVariant.Inset, Ui.CardSize.Md, "px-5 [:where(&)]:pt-4 [:where(&)]:pb-3")]
    [InlineData(Ui.CardBodyVariant.Divided, Ui.CardSize.Xs, "px-4 [:where(&)]:py-3")]
    [InlineData(Ui.CardBodyVariant.Divided, Ui.CardSize.Sm, "[:where(&)]:p-4")]
    [InlineData(Ui.CardBodyVariant.Separated, Ui.CardSize.Md, "px-6 [:where(&)]:py-4")]
    public void A_card_spaces_its_footer_by_its_body_and_its_size(Ui.CardBodyVariant body, Ui.CardSize size, string expected) =>
        Assert.Contains(expected, FooterClass(Ui.Card.Body(body).Size(size)[Ui.CardFooter["Done"]]), StringComparison.Ordinal);

    [Theory]
    [InlineData(Ui.CardBodyVariant.Separated, Ui.CardDivider.Full, Ui.CardSize.Md, "bg-zinc-900/3")]
    [InlineData(Ui.CardBodyVariant.Divided, Ui.CardDivider.Full, Ui.CardSize.Md, "border-t border-zinc-900/5")]
    [InlineData(Ui.CardBodyVariant.Divided, Ui.CardDivider.Inset, Ui.CardSize.Md, "after:inset-x-6")]
    [InlineData(Ui.CardBodyVariant.Divided, Ui.CardDivider.Inset, Ui.CardSize.Xs, "after:inset-x-4")]
    public void A_card_sets_its_footer_apart_as_its_body_is_set_apart(Ui.CardBodyVariant body, Ui.CardDivider divider, Ui.CardSize size, string expected) =>
        Assert.Contains(expected, FooterClass(Ui.Card.Body(body).Divider(divider).Size(size)[Ui.CardFooter["Done"]]), StringComparison.Ordinal);

    [Fact]
    public void A_footer_outside_a_card_is_spaced_for_the_size_it_is_given_and_a_seamless_card_sets_nothing_apart()
    {
        Assert.Contains("[:where(&)]:pt-3", FooterClass(Ui.CardFooter.Size(Ui.CardSize.Xs)["Done"]), StringComparison.Ordinal);
        Assert.Contains("[:where(&)]:pt-5", FooterClass(Ui.CardFooter["Done"]), StringComparison.Ordinal);
        Assert.DoesNotContain("bg-zinc-900/3", FooterClass(Ui.Card.Body(Ui.CardBodyVariant.Seamless)[Ui.CardFooter["Done"]]), StringComparison.Ordinal);
    }

    private static string FooterClass(Component component)
    {
        var html = component.ToHtml();
        var footer = Footer().Match(html);
        Assert.True(footer.Success, "the card drew no footer");
        return footer.Groups["class"].Value.Replace("&amp;", "&", StringComparison.Ordinal);
    }

    [GeneratedRegex("<div[^>]*?class=\"(?<class>[^\"]*)\"[^>]*?data-ui-card-footer", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Footer();
}
