using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Rask.Testing;

namespace UiTests;

public enum Kind { Letter, Box }

/// <summary>What a new parcel and a changed one both have, as generated code writes it.</summary>
public interface IParcel
{
    string? Label { get; set; }
    Kind? Kind { get; set; }
}

public sealed class NewParcel : IParcel
{
    [Display(Name = "Its label", Description = "On the box")] public string? Label { get; set; }
    [Display(Name = "Sort")] public Kind? Kind { get; set; }
}

public sealed class ChangedParcel : IParcel
{
    [Display(Name = "Its label")] public string? Label { get; set; }
    [Display(Name = "Sort")] public Kind? Kind { get; set; }
}

public sealed class Order
{
    [Display(Name = "Full name")] public string Name { get; set; } = "";
    public string? HomeTown { get; set; }
    public Kind Kind { get; set; } = Kind.Box;
    public DateOnly? Day { get; set; }
    public DateTime? Moment { get; set; }
    public bool Insured { get; set; }
    public Guid Company { get; set; }
    public Guid? Depot { get; set; }
}

/// <summary>One depot to pick.</summary>
public sealed class Depots : IChoiceSource<Guid>
{
    private static readonly ChoiceRow<Guid> North = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "North");

    public object? Question => null;

    public Task<ChoiceRowPage<Guid>> Page(
        string typed, int skip, int take, IReadOnlyCollection<Guid>? picked = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ChoiceRowPage<Guid>([North], 1, picked?.Contains(North.Id) == true ? [North] : []));

    public Task<ChoiceRow<Guid>?> Find(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<Guid>?>(id == North.Id ? North : null);
}

/// <summary>An app's own control, written as the docs say: a box for a code, over any text.</summary>
public sealed partial class CodeBox : Component, IFormControl<string>
{
    public Expression<Func<string>>? Bind { get; set; }
    public Validator<string>? Validate { get; set; }
    public Callback<string> AfterBind { get; set; }
    public string? Value { get; set; }
    public Callback<string> OnChange { get; set; }

    protected override Component? Render() => Div.Class("code")[Input.Bind(Bind!).Validate(Validate).Id(FieldScope.Here?.ControlId).AriaDescribedBy(FieldScope.Here?.DescribedBy)];
}

/// <summary>A page that keeps the member itself, in no form, and says it beside the control.</summary>
public sealed partial class DayPage : Component
{
    public DateOnly? Day { get; set; } = new DateOnly(2026, 3, 4);

    internal int Drawn { get; private set; }

    protected override Component? Render()
    {
        Drawn++;
        return Div[Ui.Calendar.Bind(() => Day), P.Id("said")[Day?.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)]];
    }
}

public sealed partial class FieldTests : ComponentTest
{
    private const string Days = "input[type=\"hidden\"]";

    private readonly Order _order = new();

    // One method draws both windows; each field says what its own request says of it.
    [Fact]
    public async Task A_field_bound_through_an_interface_goes_by_the_object_behind_it()
    {
        RaskValidation.RegisterRequiredFields(typeof(NewParcel), static _ => true);
        IParcel created = new NewParcel(), changed = new ChangedParcel();
        static Component Fields(IParcel p) => Div[Ui.Field.Bind(() => p.Label), Ui.Field.Bind(() => p.Kind)[Ui.NativeSelect]];

        var one = Render(() => Form.Model((NewParcel)created)[Fields(created)]);
        var other = Render(() => Form.Model((ChangedParcel)changed)[Fields(changed)]);
        await one.On("select").Change("Box");

        Assert.Equal(["Its label", "Sort"], one.FindAll("label").Select(static l => l.TextContent));
        Assert.Contains("On the box", one.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("On the box", other.Html, StringComparison.Ordinal);
        Assert.Equal((2, 0), (one.FindAll("label[data-required]").Count, other.FindAll("label[data-required]").Count));
        Assert.Contains("Letter", one.TextOf("select"), StringComparison.Ordinal);
        Assert.Equal(Kind.Box, created.Kind);
    }

    // A member the form asks for only sometimes: the page says when, for whatever control stands in the field.
    [Fact]
    public void A_field_is_marked_as_required_when_the_page_says_so_whichever_control_stands_in_it()
    {
        ChoiceRow<string?>[] rows = [new("a", "A")];
        IEnumerable<Component> Fields(bool? required) =>
        [
            Ui.Field.Bind(() => _order.HomeTown).Required(required),
            Ui.Field.Bind(() => _order.HomeTown).Required(required)[Ui.Combobox.Items(rows)],
            Ui.Field.Bind(() => _order.HomeTown).Required(required)[Ui.Select.Items(rows)],
            Ui.Field.Required(required)[Ui.FieldLabel["Note"], Ui.Textarea.Bind(() => _order.HomeTown)],
        ];

        var said = Render(() => Div[Fields(true)]);
        var unsaid = Render(() => Div[Fields(null)]);
        var taken = Render(() => Ui.Field.Bind(() => _order.Kind).Required(false));
        var plain = Render(() => Ui.Field.Bind(() => _order.HomeTown).Required());

        Assert.Equal((4, 4), Marks(said));
        Assert.Equal((0, 0), Marks(unsaid));
        Assert.Equal((0, 0), Marks(taken));
        Assert.Equal((1, 1), Marks(plain));

        static (int Stars, int Heard) Marks(Rendered page) => (page.FindAll("label[data-required]").Count, page.FindAll("[aria-required=\"true\"]").Count);
    }

    [Fact]
    public void A_bound_field_draws_the_label_and_a_control_that_the_label_names()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name));

        Assert.Contains("for=\"f-name\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("Full name</label>", page.Html, StringComparison.Ordinal);
        Assert.Contains("id=\"f-name\" class=\"ui-input\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_member_without_a_display_name_is_called_by_its_own_words()
    {
        var page = Render(Ui.Field.Bind(() => _order.HomeTown));

        Assert.Contains("Home town</label>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_control_written_inside_takes_the_fields_member_and_keeps_its_own_steps()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name)[Ui.Input.Placeholder("Ada").Class("w-40")]);

        Assert.Contains("ui-input w-40", page.Html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"Ada\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("id=\"f-name\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("Full name</label>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_written_label_is_the_only_one()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name)[Ui.FieldLabel["Who"]]);

        Assert.Contains("Who</label>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Full name", page.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("select-trigger", 0)]
    [InlineData("data-rask-day-typed", 1)]
    [InlineData("type=\"datetime-local\"", 2)]
    [InlineData("type=\"checkbox\"", 3)]
    public void The_control_follows_the_members_type(string drawn, int member)
    {
        Component field = member switch
        {
            0 => Ui.Field.Bind(() => _order.Kind),
            1 => Ui.Field.Bind(() => _order.Day),
            2 => Ui.Field.Bind(() => _order.Moment),
            _ => Ui.Field.Bind(() => _order.Insured),
        };

        var page = Render(field);

        Assert.Contains(drawn, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_id_without_its_rows_says_so_at_once()
    {
#pragma warning disable RASK388 // the build says it first; this is what an id it can't see says
        var refused = Assert.ThrowsAny<Exception>(() => Render(Ui.Field.Bind(() => _order.Company)));
#pragma warning restore RASK388

        Assert.Contains("Ui.Combobox.Items(", refused.ToString(), StringComparison.Ordinal);
    }

    // The id a link brought, of a row that is gone or not this reader's.
    [Theory]
    [InlineData(null, "")]
    [InlineData("11111111-1111-1111-1111-111111111111", "North")]
    [InlineData("22222222-2222-2222-2222-222222222222", "No such depot.")]
    public void A_picker_says_of_an_id_no_row_has_that_there_is_none(string? id, string says)
    {
        _order.Depot = id is null ? null : Guid.Parse(id);

        var page = Render(Ui.Combobox.Bind(() => _order.Depot).Items(new Depots()));

        Assert.Contains($"value=\"{says}\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_no_row_has_is_no_row_of_the_list_and_can_be_cleared()
    {
        _order.Company = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var page = Render(Ui.Combobox.Bind(() => _order.Company).Items(new Depots()));
        var before = page.FindAll("[role=\"option\"]").Select(static row => row.TextContent.Trim()).ToArray();

        await page.On("[data-slot=\"combobox-clear\"]").Click();

        Assert.Equal(["North"], before);
        Assert.Equal(Guid.Empty, _order.Company);
        Assert.Contains("value=\"\"", page.Html, StringComparison.Ordinal);
        Assert.False(page.Exists("[data-slot=\"combobox-clear\"]"));
    }

    [Fact]
    public void A_select_says_it_too()
    {
        _order.Depot = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var page = Render(Ui.Select.Bind(() => _order.Depot).Items(new[] { new ChoiceRow<Guid>(Guid.Parse("11111111-1111-1111-1111-111111111111"), "North") }));

        Assert.Equal("No such depot.", page.TextOf("[data-slot=\"select-value\"]"));
    }

    [Fact]
    public async Task A_refused_field_is_marked_and_its_message_stands_under_the_control_once()
    {
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[
            Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _order.Name).Validate(_ => ["No."])], Ui.Button.Submit["Save"]]);

        await page.On("form").Submit();

        Assert.Contains("data-invalid=\"true\"", page.Html, StringComparison.Ordinal);
        Assert.Single(page.Html.Split("role=\"alert\"")[1..]);
        Assert.Contains("aria-describedby=\"f-name-error\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_picked_in_a_control_of_the_kits_own_answers_the_forms_refusal_at_once()
    {
        _order.Day = new DateOnly(2026, 3, 4);
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[
            Ui.Field[Ui.FieldLabel["Day"], Ui.Calendar.Bind(() => _order.Day).Validate(day => day?.Day == 4 ? ["Closed that day."] : [])], Ui.Button.Submit["Save"]]);
        await page.On("form").Submit();
        var refused = page.Html;

        await page.On(Days).Change("2026-03-05");
        await page.On("form").Submit();
        await page.On(Days).Change("2026-03-04");
        var pickedAgain = page.Html;
        await page.On(Days).Change("2026-03-05");

        Assert.Contains("Closed that day.", refused, StringComparison.Ordinal);
        Assert.Contains("Closed that day.", pickedAgain, StringComparison.Ordinal);
        Assert.DoesNotContain("Closed that day.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_that_keeps_the_member_itself_says_the_pick_everywhere_and_is_drawn_once_for_it()
    {
#pragma warning disable RASK014 // the test counts how often this very page is drawn
        var page = new DayPage();
#pragma warning restore RASK014
        var shown = Render(page);
        var before = page.Drawn;

        await shown.On(Days).Change("2026-03-05");

        Assert.Equal("5", shown.Find("#said").TextContent);
        Assert.Equal(1, page.Drawn - before);
    }

    [Fact]
    public void A_field_the_form_has_nothing_against_draws_no_message()
    {
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _order.Name)]]);

        Assert.DoesNotContain("role=\"alert\"", page.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_control_of_the_apps_own_and_a_plain_tag_are_a_fields_control_too(bool own)
    {
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[r => [
            Ui.Field[
                Ui.FieldLabel["Name"],
                own ? CodeBox.Bind(() => r.Name).Validate(_ => ["No."]) : Input.Bind(() => r.Name).Validate(_ => ["No."]),
                Ui.FieldDescription["As on the letter."]],
            Ui.Button.Submit["Save"]]]);
        await page.On("form").Submit();

        var input = page.Find("input");

        Assert.Equal("f-name", input.Attribute("id"));
        Assert.Equal("f-name", page.Find("label").Attribute("for"));
        Assert.Equal("f-name-error f-name-description", input.Attribute("aria-describedby"));
        Assert.Equal("No.", page.Find("#f-name-error").TextContent);
    }

    [Fact]
    public void A_member_handed_over_as_an_expression_is_bound_as_one_written_in_place()
    {
        Expression<Func<string>> name = () => _order.Name;

        var page = Render(Ui.Field.Bind(name)[Ui.Input.Autofocus()]);

        Assert.Contains("Full name</label>", page.Html, StringComparison.Ordinal);
        Assert.True(page.Find("#f-name").Attributes.ContainsKey("autofocus"));
    }

    [Fact]
    public void A_written_error_wins_over_the_drawn_one()
    {
        var page = Render(Ui.Field[Ui.FieldError["Mine."], Ui.Input.Bind(() => _order.Name)]);

        Assert.Single(page.Html.Split("role=\"alert\"")[1..]);
        Assert.True(page.Html.IndexOf("Mine.", StringComparison.Ordinal) < page.Html.IndexOf("ui-input", StringComparison.Ordinal));
    }

    [Fact]
    public void A_field_without_a_bound_control_is_plain_markup()
    {
        var page = Render(Ui.Field[Ui.FieldLabel.For("a")["A"], Ui.Input.Id("a")]);

        Assert.DoesNotContain("aria-describedby", page.Html, StringComparison.Ordinal);
        Assert.Contains("for=\"a\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_spaces_its_icon_by_where_it_stands()
    {
        var page = Render(Ui.Button[Lucide.Plus, "New"]);

        Assert.Contains("data-icon=\"inline-start\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("ui-button-variant-default ui-button-size-default", page.Html, StringComparison.Ordinal);
    }
}
