#pragma warning disable RASK014 // test-defined components constructed directly

namespace Rask.Testing.Tests;

using static Rask.Markup;

// A page driven the way a person drives it — found by what they see, never by a selector.
public sealed partial class UserActionsTests
{
    public sealed class Product
    {
        public string Name { get; set; } = "";
        public bool InStock { get; set; }
        public string Colour { get; set; } = "red";
    }

    private sealed partial class ProductForm : Component
    {
        private readonly Product _product = new();
        private string _saved = "";

        protected override Component? Render() =>
        [
            Form.Model(_product).OnSubmit(p => _saved = $"Saved {p.Name}, in stock {p.InStock}, {p.Colour}")[
                Label.For("name")["Name"],
                Input.Bind(() => _product.Name).Id("name"),
                Label.For("stock")["In stock"],
                Input.Bind(() => _product.InStock).Type(InputType.Checkbox).Id("stock"),
                Label.For("colour")["Colour"],
                Select.Bind(() => _product.Colour).Id("colour")[Option.Value("red")["Red"], Option.Value("green")["Green"]],
                Input.Value("").Placeholder("Search").Name("q"),
                Button.Type(ButtonType.Submit)["Save"]
            ],
            P.Id("saved")[_saved]
        ];
    }

    /// <summary>A form a fieldset disables, a field and a button disabled by themselves, and one that is usable beside them.</summary>
    private sealed partial class Locked : Component
    {
        private readonly Product _product = new();
        private string _done = "nothing";

        protected override Component? Render() =>
        [
            Form.Model(_product).OnSubmit(_ => _done = "saved")[
                Fieldset.Disabled(true)[
                    Input.Bind(() => _product.Name).AriaLabel("Name").Live(),
                    Input.Bind(() => _product.InStock).Type(InputType.Checkbox).AriaLabel("In stock").Live(),
                    Select.Bind(() => _product.Colour).AriaLabel("Shade").Live()[Option.Value("red")["Red"]],
                    Button.Type(ButtonType.Submit)["Save"]
                ]
            ],
            Input.Bind(() => _product.Colour).AriaLabel("Colour").Live(),
            Input.Bind(() => _product.Name).AriaLabel("Note").Disabled(true).Live(),
            Input.Bind(() => _product.Name).AriaLabel("Kept").ReadOnly(true).Live(),
            Button.Disabled(true).OnClick(() => _done = "deleted")["Delete"],
            P[$"done={_done} colour={_product.Colour}"]
        ];
    }

    [Fact]
    public async Task What_a_reader_cannot_use_fails_the_test_that_uses_it_and_says_why()
    {
        var page = Rendered.Render(new Locked());

        var typed = await Assert.ThrowsAsync<PageException>(() => page.Type("Tea").Into("Name"));
        var ticked = await Assert.ThrowsAsync<PageException>(() => page.Check("In stock"));
        var picked = await Assert.ThrowsAsync<PageException>(() => page.Pick("Red").From("Shade"));
        var submitted = await Assert.ThrowsAsync<PageException>(async () => await page.Click("Save"));
        var alone = await Assert.ThrowsAsync<PageException>(() => page.Type("Tea").Into("Note"));
        var kept = await Assert.ThrowsAsync<PageException>(() => page.Type("Tea").Into("Kept"));
        var pressed = await Assert.ThrowsAsync<PageException>(async () => await page.Click("Delete"));
        await page.Type("green").Into("Colour");

        Assert.All([typed, ticked, picked, submitted], static e => Assert.Contains("is in a disabled fieldset", e.Message, StringComparison.Ordinal));
        Assert.All([alone, pressed], static e => Assert.Contains("is disabled, so a reader cannot use it.", e.Message, StringComparison.Ordinal));
        Assert.Contains("is read-only", kept.Message, StringComparison.Ordinal);
        page.Shows("done=nothing colour=green");
    }

    private sealed partial class Loader : Component
    {
        private string _state = "Loading…";

        protected override async Task OnMount()
        {
            await Task.Delay(50);
            _state = "Loaded";
        }

        protected override Component? Render() => P[_state];
    }

    private sealed partial class Groceries : Component
    {
        private string _deleted = "nothing";

        protected override Component? Render() =>
        [
            Ul[
                Li["Tea ", Button.OnClick(() => _deleted = "Tea")["Delete"]],
                Li["Coffee ", Button.OnClick(() => _deleted = "Coffee")["Delete"]]
            ],
            P[$"Deleted {_deleted}"]
        ];
    }

    [Fact]
    public async Task Typing_into_a_labelled_field_and_submitting_saves_what_was_typed()
    {
        var page = Rendered.Render(new ProductForm());

        await page.Type("Tea").Into("Name");
        await page.Click("Save");

        page.Shows("Saved Tea, in stock False, red");
    }

    [Fact]
    public async Task Ticking_a_box_and_picking_an_option_are_both_saved()
    {
        var page = Rendered.Render(new ProductForm());

        await page.Check("In stock");
        await page.Pick("Green").From("Colour");
        await page.Click("Save");

        page.Shows("in stock True, green");
    }

    [Fact]
    public async Task A_part_of_a_label_hidden_from_assistive_tech_is_not_part_of_its_name()
    {
        var product = new Product();
        var page = Rendered.Render(() => Form.Model(product)[
            Label.For("name")["Name", Span.Aria("hidden", "true")["Required"]],
            Input.Bind(() => product.Name).Id("name")
        ]);

        var failure = await Record.ExceptionAsync(() => page.Type("Tea").Into("Name"));

        Assert.Null(failure);
    }

    [Fact]
    public async Task A_field_can_be_found_by_its_placeholder()
    {
        var page = Rendered.Render(new ProductForm());

        var failure = await Record.ExceptionAsync(() => page.Type("tea").Into("Search"));

        // Found, and refused for the honest reason: nothing listens to it.
        Assert.Contains("has no input or change handler", failure?.Message);
    }

    [Fact]
    public async Task A_field_nobody_labelled_so_fails_listing_the_fields_there_are()
    {
        var page = Rendered.Render(new ProductForm());

        var failure = await Assert.ThrowsAsync<PageException>(() => page.Type("Tea").Into("Title"));

        Assert.Contains("No field is labelled \"Title\"", failure.Message);
        Assert.Contains("Search", failure.Message);
    }

    [Fact]
    public void Shows_waits_for_async_work_to_land()
    {
        var page = Rendered.Render(new Loader());

        page.Shows("Loaded");

        page.DoesNotShow("Loading…");
    }

    [Fact]
    public void Shows_fails_saying_what_the_page_shows_instead()
    {
        var page = Rendered.Render(new Loader());
        page.Patience = TimeSpan.FromMilliseconds(200);

        var failure = Assert.Throws<PageException>(() => page.Shows("Product saved"));

        Assert.Contains("Expected the page to show \"Product saved\"", failure.Message);
        Assert.Contains("Loaded", failure.Message);
    }

    [Fact]
    public async Task An_ambiguous_click_asks_for_a_region_and_In_picks_the_one_meant()
    {
        var page = Rendered.Render(new Groceries());

        var ambiguous = await Assert.ThrowsAsync<PageException>(async () => await page.Click("Delete"));
        await page.Click("Delete").In("Coffee");

        Assert.Contains("found 2", ambiguous.Message);
        page.Shows("Deleted Coffee");
    }

    [Fact]
    public void Shows_In_narrows_the_check_to_one_region()
    {
        var page = Rendered.Render(new Groceries());

        page.Shows("Tea").In("Tea");

        Assert.Throws<PageException>(() => page.Shows("Tea").In("Coffee"));
    }
}
