using Rask.Site.Features;
using Rask.Site.Tests.Infrastructure;
using Rask.Values;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

public sealed partial class NestedFormDemosTests : ComponentTest
{
    [Fact]
    public void NestedSubObjectDemo_renders_all_fields_and_the_shipping_fieldset()
    {
        var html = new LiveHost(() => NestedSubObjectDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("nf-name", html);
        Assert.Contains("nf-email", html);
        Assert.Contains("Shipping address", html);
        Assert.Contains("nf-street", html);
        Assert.Contains("nf-city", html);
        Assert.Contains("nf-country", html);
        Assert.Contains("Place order", html);
    }

    [Fact]
    public void NestedListForeachDemo_starts_with_a_seeded_line_item()
    {
        var html = new LiveHost(() => NestedListForeachDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("Coffee beans (250g)", html);
        Assert.Contains("nf-list-add", html);
        Assert.Contains("nf-list-submit", html);
    }

    [Fact]
    public void NestedListIndexerDemo_starts_with_a_seeded_sku()
    {
        var html = new LiveHost(() => NestedListIndexerDemo, TestServices.Default()).RenderAsLiveRoot();

        Assert.Contains("WIDGET-1", html);
        Assert.Contains("nf-idx-add", html);
    }

    [Fact]
    public async Task NestedSubObjectDemo_says_an_address_problem_under_the_nested_field_it_names()
    {
        var page = Rask.Testing.Rendered.Render(() => NestedSubObjectDemo);

        await page.On("#nf-name").Change("Pat");
        await page.On("#nf-email").Change("pat@example.com");
        await page.On("#nf-country").Change("us");
        await page.On("form").Submit();

        Assert.Contains("Street is required.", page.Html, StringComparison.Ordinal);
        Assert.Contains("City is required.", page.Html, StringComparison.Ordinal);
        Assert.Contains("Use the ISO 2-letter code.", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Name is required.", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Checked out as", page.Html, StringComparison.Ordinal);
    }

    // --- The models' own rules (IRules), asked without rendering ---

    [Fact]
    public async Task An_empty_CheckoutModel_names_the_name_email_and_each_address_field()
    {
        var model = new CheckoutModel();

        var problems = await Problems.Of(model);

        Assert.Equal(["Name", "Email", "Address.Street", "Address.City", "Address.Country"], problems.Select(static p => p.Field));
    }

    [Fact]
    public async Task A_CheckoutModel_with_an_invalid_email_says_so_under_email()
    {
        var model = Filled();
        model.Email = "not-an-email";

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Email", "Looks like an invalid email.")], problems);
    }

    [Theory]
    [InlineData("usa")]
    [InlineData("us")]
    [InlineData("U1")]
    public async Task A_CheckoutModel_with_a_non_ISO_country_names_the_nested_country(string country)
    {
        var model = Filled();
        model.Address.Country = country;

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Address.Country", "Use the ISO 2-letter code.")], problems);
    }

    [Fact]
    public async Task A_filled_CheckoutModel_with_a_valid_ISO_country_has_no_problems()
    {
        var model = Filled();

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    [Fact]
    public async Task A_cart_names_the_row_whose_quantity_is_below_one_by_its_place()
    {
        var model = new CartModel { Items = [new LineItem { Description = "x" }, new LineItem { Description = "y", Quantity = 0 }] };

        var problems = await Problems.Of(model);

        Assert.Equal([new Problem("Items[1].Quantity", "Quantity must be at least 1.")], problems);
    }

    [Fact]
    public async Task A_cart_row_with_no_description_or_too_long_a_one_is_named_by_its_place()
    {
        var model = new CartModel { Items = [new LineItem(), new LineItem { Description = new string('x', 81) }] };

        var problems = await Problems.Of(model);

        Assert.Equal(
            [new Problem("Items[0].Description", "Description is required."), new Problem("Items[1].Description", "Description must be 80 characters or fewer.")],
            problems);
    }

    [Fact]
    public async Task An_invoice_names_a_bad_sku_code_and_a_zero_price_by_the_row_they_are_on()
    {
        var model = new InvoiceModel { Skus = [new SkuRow { Code = "WIDGET-1" }, new SkuRow { Code = "ab", Price = 0m }] };

        var problems = await Problems.Of(model);

        Assert.Equal(["Skus[1].Code", "Skus[1].Price"], problems.Select(static p => p.Field));
    }

    [Fact]
    public async Task An_invoice_of_valid_rows_has_no_problems()
    {
        var model = new InvoiceModel { Skus = [new SkuRow { Code = "WIDGET-1", Price = 12.5m }] };

        var problems = await Problems.Of(model);

        Assert.Empty(problems);
    }

    private static CheckoutModel Filled() => new()
    {
        Name = "Pat",
        Email = "pat@example.com",
        Address = new AddressModel { Street = "1 Main", City = "Town", Country = "US" },
    };
}
