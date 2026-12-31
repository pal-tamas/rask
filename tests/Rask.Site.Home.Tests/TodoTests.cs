using Todos;

namespace Rask.Site.Home;

/// <summary>What the first file on the page says of itself.</summary>
public sealed class TodoTests
{
    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    [InlineData(0, false)]
    public void A_title_has_one_to_forty_characters(int length, bool holds)
    {
        var text = new string('a', length);

        var taken = Record.Exception(() => Title.Create(text)) is null;

        Assert.Equal(holds, taken);
    }

    [Fact]
    public async Task A_todo_is_completed_reopened_and_deleted()
    {
        await using var db = await TestDatabase.Start();
        var made = await Todo.Create(Title.Create("Buy bread"));

        await Todo.Complete(made.Id);
        var completed = (await Todo.OrderBy(t => t.Id))[0].Done;
        await Todo.Reopen(made.Id);
        var reopened = (await Todo.OrderBy(t => t.Id))[0].Done;
        await Todo.Delete(made.Id);

        Assert.False(made.Done);
        Assert.True(completed);
        Assert.False(reopened);
        Assert.Empty(await Todo.OrderBy(t => t.Id));
    }
}
