using Todos;

namespace Rask.Site.Home;

/// <summary>The second file: what a reader does on the page, and what is stored for it.</summary>
public sealed partial class TodosPageTests : ComponentTest
{
    [Fact]
    public async Task A_todo_is_added_ticked_and_deleted_on_the_page()
    {
        await using var db = await TestDatabase.Start();
        var page = Rendered.Render(() => TodosPage);
        page.Shows("Nothing to do.");

        await page.Type("Buy bread").Into("Title");
        await page.Click("Add");
        page.Shows("1 left");
        await page.Check("Buy bread");
        page.Shows("0 left");
        await page.On("li button").Click();

        page.Shows("Nothing to do.");
        Assert.Empty(await Todo.OrderBy(t => t.Id));
    }

    [Fact]
    public async Task A_title_too_long_is_told_under_the_field_and_nothing_is_stored()
    {
        await using var db = await TestDatabase.Start();
        const string Long = "Buy bread, butter, milk, tea and a big cake";
        var page = Rendered.Render(() => TodosPage);

        await page.Type(Long).Into("Title");
        await page.Click("Add");

        page.Shows("Enter at most 40 characters.");
        Assert.Equal(Long, page.Find("input[type=\"text\"]").Attribute("value"));
        Assert.Empty(await Todo.OrderBy(t => t.Id));
    }
}
