using Rask.Testing;
using Rask.Wire;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     A plain form's rows: a <c>List&lt;Row&gt;</c> the component holds, drawn by hand, added to with the list's <c>Add</c>
///     and taken out with its <c>Remove</c> — each row's control posted under its place, and every refusal the entry
///     names by a row's place said under that row as the list now stands. (Kept from the dropped row-verbs car, onto the
///     plain form.)
/// </summary>
public sealed class UiFormRowsTests
{
    [Fact]
    public void Each_rows_control_posts_under_its_place_in_the_list()
    {
        var form = new ManifestForm();
        form.Stow("Wine", "Olives");

        var page = Rendered.Render(form);

        Assert.True(page.Exists("input[name='Items[0].Crates']"));
        Assert.True(page.Exists("input[name='Items[1].Crates']"));
    }

    [Fact]
    public async Task A_row_added_with_the_lists_Add_and_one_taken_out_with_its_Remove_reach_the_submit_in_order()
    {
        var form = new ManifestForm();
        form.Stow("Wine", "Olives");
        var page = Rendered.Render(form);

        await page.On("#remove-0").Click();
        await page.On("#add").Click();
        await page.On("#cargo-1").Change("Figs");
        await page.On("#crates-1").Change("4");
        await page.On("form").Submit();

        Assert.Equal(["Olives", "Figs"], form.Sent.Select(static i => i.Cargo));
        Assert.Equal(4, form.Sent[1].Crates);
    }

    [Fact]
    public async Task Every_refused_row_is_told_at_once_under_its_own_row()
    {
        var form = new ManifestForm
        {
            Thrown = new TestRefusal(new FieldFailure("Unlucky.", ["Items[0].Crates"]), new FieldFailure("No figs.", ["items[2].Cargo"])),
        };
        form.Stow("Wine", "Olives", "Figs");
        var page = Rendered.Render(form);

        await page.On("form").Submit();

        Assert.Contains("Unlucky.", page.TextOf("#crates-0-error"), StringComparison.Ordinal);
        Assert.Contains("No figs.", page.TextOf("#cargo-2-error"), StringComparison.Ordinal);
        Assert.Equal("", page.TextOf("#crates-1-error"));
    }

    [Fact]
    public async Task A_refusal_after_a_row_was_taken_out_lands_on_the_row_now_at_that_place()
    {
        var form = new ManifestForm { Thrown = new TestRefusal("Unlucky.", "Items[0].Crates") };
        form.Stow("Wine", "Olives");
        var page = Rendered.Render(form);

        await page.On("#remove-0").Click();
        await page.On("form").Submit();

        Assert.Equal("Olives", page.Find("#cargo-0").Attribute("value"));
        Assert.Contains("Unlucky.", page.TextOf("#crates-0-error"), StringComparison.Ordinal);
    }

    private sealed class Item
    {
        public string? Cargo { get; set; }

        public int? Crates { get; set; }
    }

    private sealed class ManifestForm : Rask.Core.Component
    {
        private List<Item> Items = [];

        internal Exception? Thrown { get; init; }

        internal List<Item> Sent { get; private set; } = [];

        internal void Stow(params string[] cargo) => Items = [.. cargo.Select(static c => new Item { Cargo = c, Crates = 1 })];

        protected override Rask.Core.Component? Render() =>
            Ui.Form.OnSubmit(() => Ship(Items))[
                Items.Select((item, at) => Div.Key(item)[
                    Ui.Input.Bind(() => item.Cargo).Label("Cargo").Id($"cargo-{at}"),
                    Ui.Input.Bind(() => item.Crates).Label("Crates").Id($"crates-{at}"),
                    Ui.Button.Id($"remove-{at}").OnClick(() => Items.Remove(item))["Remove"]
                ]),
                Ui.Button.Id("add").OnClick(() => Items.Add(new()))["Add"],
                Ui.Button.Submit["Save"]
            ];

        // What an entry is to the form: handed the rows, refusing with what it throws.
        private Task Ship(List<Item> items)
        {
            Sent = [.. items];
            return Thrown is null ? Task.CompletedTask : Task.FromException(Thrown);
        }
    }
}
