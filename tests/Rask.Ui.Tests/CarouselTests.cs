using Rask.Testing;

namespace UiTests;

public sealed partial class CarouselTests : ComponentTest
{
    private Ui.CarouselApi? _heard;

    [Fact]
    public void Its_parts_know_which_way_it_lies()
    {
        var page = Render(() => Ui.Carousel.Vertical[Ui.CarouselContent[Ui.CarouselItem["One"], Ui.CarouselItem["Two"]], Ui.CarouselPrevious, Ui.CarouselNext]);

        var view = page.Find("[data-slot=\"carousel-content\"]");
        var slides = page.FindAll("[data-slot=\"carousel-item\"]");

        Assert.Equal("vertical", page.Find("[role=\"region\"]").Attribute("data-rask-slides"));
        Assert.Equal("vertical", view.Attribute("data-rask-slides-view"));
        Assert.All(slides, static slide => Assert.Equal("ui-carousel-item ui-carousel-item-else", slide.Attribute("class")));
        Assert.All(slides, static slide => Assert.Equal("slide", slide.Attribute("aria-roledescription")));
    }

    [Fact]
    public void Its_buttons_wait_for_the_browser_to_say_where_there_is_to_go()
    {
        var page = Render(() => Ui.Carousel[Ui.CarouselContent[Ui.CarouselItem["One"]], Ui.CarouselPrevious, Ui.CarouselNext]);

        var buttons = page.FindAll("button");

        Assert.Equal(["previous", "next"], buttons.Select(static b => b.Attribute("data-rask-slides-go")));
        Assert.All(buttons, static b => Assert.NotNull(b.Attribute("disabled")));
        Assert.Equal(["Previous slide", "Next slide"], buttons.Select(static b => b.TextContent));
    }

    [Fact]
    public void What_it_is_asked_stands_on_it()
    {
        var page = Render(() => Ui.Carousel.Align(Ui.Align.Start).Loop().Autoplay(2000)[Ui.CarouselContent[Ui.CarouselItem["One"]]]);

        var root = page.Find("[data-slot=\"carousel\"]");

        Assert.Equal("start", root.Attribute("data-rask-slides-align"));
        Assert.NotNull(root.Attribute("data-rask-slides-loop"));
        Assert.Equal("2000", root.Attribute("data-rask-slides-autoplay"));
        Assert.Empty(page.FindAll("input"));
    }

    [Fact]
    public async Task The_page_hears_which_slide_is_shown_and_nothing_a_browser_makes_up()
    {
        var page = Render(() => Ui.Carousel.OnSelect(api => _heard = api)[Ui.CarouselContent[Ui.CarouselItem["One"], Ui.CarouselItem["Two"]]]);

        await page.On("input").Change("1 2");
        var right = _heard;
        await page.On("input").Change("7 2");
        await page.On("input").Change("x");

        Assert.Equal(new Ui.CarouselApi(1, 2), right);
        Assert.Equal(new Ui.CarouselApi(1, 2), _heard);
    }
}
