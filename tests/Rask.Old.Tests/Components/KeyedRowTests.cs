using Rask.Core;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>What a page says of a part by a step that is no property goes with it where a row's key keeps another instance: the question before a delete, a form's model.</summary>
public sealed class KeyedRowTests
{
    [Fact]
    public void A_menu_item_of_a_new_row_asks_its_own_question_though_another_item_is_gone()
    {
        string[] rows = ["a"];
        var before = true;
        var page = Rendered.Render(() => Div[
            before ? Ui.Menu[Ui.MenuItem.OnClick(() => { }).Confirm("Before?")["Before"]] : null,
            rows.Select(row => (Component)Ui.Menu.Key(row).Class("row-" + row)[Ui.MenuItem.OnClick(() => { }).Confirm("Delete " + row + "?")["Delete"]])
        ]);

        (rows, before) = (["b", "a"], false);
        page.Render();

        Assert.Equal(["Delete b?", "Delete a?"], page.FindAll("[data-rask-confirm]").Select(static item => item.Attribute("data-rask-confirm")!));
    }

    [Fact]
    public async Task A_form_in_a_keyed_box_shows_and_saves_the_model_the_page_gives_it_now()
    {
        var saved = new List<string>();
        var note = new Note { Text = "first" };
        var page = Rendered.Render(() => Div[Div.Key("box")[Ui.Form.Model(note).OnSubmit(n => { saved.Add(n.Text); return Task.CompletedTask; })[n => Ui.Input.Bind(() => n.Text)]]]);

        note = new Note { Text = "second" };
        page.Render();
        Assert.Equal("second", page.Find("input").Attribute("value"));
        await page.On("form").Submit();

        Assert.Equal(["second"], saved);
    }

    private sealed class Note
    {
        public string Text { get; set; } = "";
    }
}
