using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

/// <summary>What a pump does by itself; nothing is an answer.</summary>
[Flags]
public enum Autos
{
    None = 0,
    [Display(Name = "Sets its clock", Description = "Once an hour")] Clock = 1,
    [Display(Name = "Reads its state")] Status = 2,
    Chips = 4,
    All = Clock | Status | Chips,
}

/// <summary>The days a shop is open: one at least.</summary>
[Flags]
public enum OpenOn : byte
{
    Weekdays = 1,
    Saturday = 2,
    Sunday = 128,
}

/// <summary>A member that holds several values of a <c>[Flags]</c> enum is a group of boxes, one for each, under the member's name.</summary>
public sealed partial class FlagsFieldTests : ComponentTest
{
    private readonly Station _station = new() { Autos = Autos.Status };

    [Fact]
    public void It_is_a_fieldset_of_a_box_per_named_bit_with_the_words_of_the_domain()
    {
        var page = Render(() => Ui.Field.Bind(() => _station.Autos));

        Assert.Equal(("fieldset", "field-set"), (page.Find("fieldset").Tag, page.Find("fieldset").Attribute("data-slot")));
        Assert.Equal("What it does by itself", page.TextOf("legend"));
        Assert.Single(page.FindAll("[data-slot=\"checkbox-group\"]"));
        Assert.Equal(["Sets its clock", "Reads its state", "Chips"], page.FindAll("label").Select(static label => label.TextContent));
        Assert.Equal([false, true, false], page.FindAll("input").Select(static box => box.Attributes.ContainsKey("checked")));
        Assert.Contains("Once an hour", page.Html, StringComparison.Ordinal);
        Assert.Equal(page.FindAll("input").Select(static box => box.Id), page.FindAll("label").Select(static label => label.Attribute("for")));
    }

    [Fact]
    public async Task Each_box_turns_its_own_bit_and_none_is_an_answer_where_the_enum_names_it()
    {
        var page = Render(() => Form.Model(_station)[Ui.Field.Bind(() => _station.Autos)]);

        await page.On("#" + page.FindAll("input")[0].Id).Change("true");
        Assert.Equal(Autos.Clock | Autos.Status, _station.Autos);
        await page.On("#" + page.FindAll("input")[1].Id).Change("false");
        await page.On("#" + page.FindAll("input")[0].Id).Change("false");

        Assert.Equal(Autos.None, _station.Autos);
        Assert.Empty(page.FindAll("[data-slot=\"field-error\"]"));
    }

    [Fact]
    public async Task Where_the_enum_names_no_none_one_at_least_is_asked_for()
    {
        _station.Open = OpenOn.Sunday;
        var page = Render(() => Form.Model(_station)[Ui.Field.Bind(() => _station.Open)]);

        await page.On("#" + page.FindAll("input")[2].Id).Change("false");

        Assert.Equal(Rules.Required, page.TextOf("[data-slot=\"field-error\"]"));
        await page.On("#" + page.FindAll("input")[1].Id).Change("true");
        Assert.Equal(OpenOn.Saturday, _station.Open);
        Assert.Empty(page.FindAll("[data-slot=\"field-error\"]"));
    }

    [Fact]
    public void A_member_that_may_be_nothing_starts_with_none_ticked_and_the_page_may_say_the_legend()
    {
        var page = Render(() => Ui.Field.Bind(() => _station.Maybe).Id("own")[Ui.FieldLegend["Perhaps"]]);

        Assert.Equal("Perhaps", page.TextOf("legend"));
        Assert.Equal("own", page.Find("fieldset").Id);
        Assert.All(page.FindAll("input"), static box => Assert.False(box.Attributes.ContainsKey("checked")));
    }

    [Fact]
    public void A_bool_stays_one_box()
    {
        Assert.Single(Render(() => Ui.Field.Bind(() => _station.Manned)).FindAll("input"));
    }

    // "At least one pistol" had no place: only a control's own member was told of.
    [Fact]
    public async Task What_a_whole_list_is_refused_for_stands_under_it()
    {
        var page = Render(() => Form.Model(_station).OnSubmit(static _ => { })[
            Ui.FieldError.Class("list").Bind(() => _station.Pistols),
            Ui.FieldError.Class("name").Bind(() => _station.Name)
        ]);
        Assert.Empty(page.FindAll("[data-slot=\"field-error\"]"));

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal("One pistol at least.", Assert.Single(page.FindAll("[data-slot=\"field-error\"]")).TextContent);
    }

    private sealed class Station : IRules
    {
        [Display(Name = "What it does by itself")] public Autos Autos { get; set; }

        public Autos? Maybe { get; set; }

        public OpenOn Open { get; set; }

        public bool Manned { get; set; }

        public string Name { get; set; } = "";

        public List<string> Pistols { get; set; } = [];

        public async IAsyncEnumerable<Problem> Rules()
        {
            await Task.CompletedTask;
            if (Pistols.Count == 0)
            {
                yield return Problem.At(Pistols, "One pistol at least.");
            }
        }
    }
}
