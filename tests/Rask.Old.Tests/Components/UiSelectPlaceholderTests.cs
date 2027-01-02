using Rask.Core;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary><c>.Placeholder()</c> with no words on <c>Ui.Select</c>: the catalog's "Choose...", in the reader's language.</summary>
public sealed partial class UiSelectPlaceholderTests
{
    private sealed class Order
    {
        public string? Country { get; set; }
    }

    private static Component Select(Order order) =>
        Ui.Select.Bind(() => order.Country).Listbox.Placeholder()[Ui.SelectOption.Value("hu")["Hungary"], Ui.SelectOption.Value("at")["Austria"]];

    [Fact]
    public void A_placeholder_with_no_words_is_the_catalogs_choose()
    {
        var order = new Order();

        var page = Rendered.Render(() => Select(order));

        Assert.Equal("Choose...", page.FindAll("[data-ui-select-placeholder]")[0].TextContent.Trim());
    }

    [Fact]
    public void In_Hungarian_it_is_the_catalogs_hungarian()
    {
        var order = new Order();

        var placeholder = KitCulture.In("hu", () => Rendered.Render(() => Select(order)).FindAll("[data-ui-select-placeholder]")[0].TextContent.Trim());

        Assert.Equal("Válasszon…", placeholder);
    }
}
