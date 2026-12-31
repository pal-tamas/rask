using Rask.Testing;

namespace UiTests;

public sealed class Everything
{
    public string Name { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Insured { get; set; }
    public Kind Kind { get; set; }
    public int Amount { get; set; } = 3;
    public DateOnly? Day { get; set; }
    public string Code { get; set; } = "";
    public Guid? Depot { get; set; }
    public Guid[] Depots { get; set; } = [];
}

/// <summary>A control over a member takes an id, <c>data-*</c> and <c>aria-*</c> as a plain element does, on what the keyboard and a screen reader meet.</summary>
public sealed partial class BoundControlTests : ComponentTest
{
    private static readonly Everything _all = new();

    private static readonly (string, string?)[] _aria = [("label", "Said here")];

    private static readonly (string, string?)[] _data = [("row", "7")];

    private static readonly (string, string?)[] _more = [("title", "On hover"), ("x-own", "1")];

    private static readonly ChoiceRow<Guid>[] _rows = [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "North")];

    public static TheoryData<string> Controls => [.. Every.Keys];

    private static Dictionary<string, Func<Component>> Every { get; } = new(StringComparer.Ordinal)
    {
        ["Input"] = static () => Ui.Input.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Input of a number"] = static () => Ui.Input.Bind(() => _all.Amount).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["InputGroupInput"] = static () => Ui.InputGroup[Ui.InputGroupInput.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["SidebarInput"] = static () => Ui.SidebarInput.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Textarea"] = static () => Ui.Textarea.Bind(() => _all.Notes).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["InputGroupTextarea"] = static () => Ui.InputGroup[Ui.InputGroupTextarea.Bind(() => _all.Notes).Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Checkbox"] = static () => Ui.Checkbox.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Switch"] = static () => Ui.Switch.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Toggle"] = static () => Ui.Toggle.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data).Attributes(_more)["B"],
        ["ToggleGroup"] = static () => Ui.ToggleGroup.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["RadioGroup"] = static () => Ui.RadioGroup.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["NativeSelect"] = static () => Ui.NativeSelect.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Select"] = static () => Ui.Select.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Select of rows"] = static () => Ui.Select.Bind(() => _all.Depot).Items(_rows).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Combobox"] = static () => Ui.Combobox.Bind(() => _all.Depot).Items(new Depots()).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Combobox of several"] = static () => Ui.Combobox.Bind(() => _all.Depots).Items(new Depots()).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Select bound to nothing"] = static () => Ui.Select.Items(_rows).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Combobox bound to nothing"] = static () => Ui.Combobox.Items(_rows).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Input of a file"] = static () => Ui.Input.OnFiles(static files => _ = files.Count).Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Input bound to nothing"] = static () => Ui.Input.Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Textarea bound to nothing"] = static () => Ui.Textarea.Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Checkbox bound to nothing"] = static () => Ui.Checkbox.Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Switch bound to nothing"] = static () => Ui.Switch.Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Toggle bound to nothing"] = static () => Ui.Toggle.Id("own").Aria(_aria).Data(_data).Attributes(_more)["B"],
        ["ToggleGroup bound to nothing"] = static () => Ui.ToggleGroup.Id("own").Aria(_aria).Data(_data).Attributes(_more)[Ui.ToggleGroupItem["B"]],
        ["RadioGroup bound to nothing"] = static () => Ui.RadioGroup.Id("own").Aria(_aria).Data(_data).Attributes(_more)[Ui.RadioGroupItem.Value("a")],
        ["NativeSelect bound to nothing"] = static () => Ui.NativeSelect.Id("own").Aria(_aria).Data(_data).Attributes(_more)[Ui.NativeSelectOption.Value("a")["A"]],
        ["Calendar bound to nothing"] = static () => Ui.Calendar.Id("own").Aria(_aria).Data(_data).Attributes(_more),
        ["Input in its field"] = static () => Ui.Field.Bind(() => _all.Name)[Ui.Input.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["InputGroupInput in its field"] = static () => Ui.Field.Bind(() => _all.Name)[Ui.InputGroupInput.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["SidebarInput in its field"] = static () => Ui.Field.Bind(() => _all.Name)[Ui.SidebarInput.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Textarea in its field"] = static () => Ui.Field.Bind(() => _all.Notes)[Ui.Textarea.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["InputGroupTextarea in its field"] = static () => Ui.Field.Bind(() => _all.Notes)[Ui.InputGroupTextarea.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Checkbox in its field"] = static () => Ui.Field.Bind(() => _all.Insured)[Ui.Checkbox.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Switch in its field"] = static () => Ui.Field.Bind(() => _all.Insured)[Ui.Switch.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Toggle in its field"] = static () => Ui.Field.Bind(() => _all.Insured)[Ui.Toggle.Id("own").Aria(_aria).Data(_data).Attributes(_more)["B"]],
        ["ToggleGroup in its field"] = static () => Ui.Field.Bind(() => _all.Kind)[Ui.ToggleGroup.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["RadioGroup in its field"] = static () => Ui.Field.Bind(() => _all.Kind)[Ui.RadioGroup.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["NativeSelect in its field"] = static () => Ui.Field.Bind(() => _all.Kind)[Ui.NativeSelect.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Select in its field"] = static () => Ui.Field.Bind(() => _all.Kind)[Ui.Select.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Combobox in its field"] = static () => Ui.Field.Bind(() => _all.Depot)[Ui.Combobox.Items(new Depots()).Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Calendar in its field"] = static () => Ui.Field.Bind(() => _all.Day)[Ui.Calendar.Id("own").Aria(_aria).Data(_data).Attributes(_more)],
        ["Calendar"] = static () => Ui.Calendar.Bind(() => _all.Day).Id("own").Aria(_aria).Data(_data).Attributes(_more),
    };

    [Theory]
    [MemberData(nameof(Controls))]
    public void It_says_what_the_page_says_of_it(string control)
    {
        var page = Render(Every[control]);

        var own = page.Find("#own");

        Assert.Equal("Said here", own.Attribute("aria-label"));
        Assert.Equal("7", own.Attribute("data-row"));
        Assert.Equal(("On hover", "1"), (own.Attribute("title"), own.Attribute("x-own")));
        Assert.Single(page.FindAll("[data-row]"));
        Assert.Single(page.FindAll("[x-own]"));
    }

    [Fact]
    public void A_field_over_a_member_says_what_the_page_says_of_its_box()
    {
        var field = Render(static () => Ui.Field.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data).Attributes(_more)).Find("#own");

        Assert.Equal(("field", "Said here", "7", "On hover"), (field.Attribute("data-slot"), field.Attribute("aria-label"), field.Attribute("data-row"), field.Attribute("title")));
    }

    // Cells have an id each, and a slider's thumbs a name each: what stands for the control says the rest.
    [Fact]
    public void A_code_and_a_slider_say_it_where_a_name_belongs()
    {
        var code = Render(static () => Ui.InputOTP.Bind(() => _all.Code).Aria(_aria).Data(_data).Attributes(_more));
        var slider = Render(static () => Ui.Slider.Bind(() => _all.Amount).Aria(_aria).Data(_data).Attributes(_more));

        Assert.Equal(("Said here", "7"), (code.Find("[role=\"group\"]").Attribute("aria-label"), code.Find("[role=\"group\"]").Attribute("data-row")));
        Assert.Equal(("On hover", "On hover"), (code.Find("[role=\"group\"]").Attribute("title"), slider.Find("[data-slot=\"slider\"]").Attribute("title")));
        Assert.Equal(("Said here", "7"), (slider.Find("[type=\"range\"]").Attribute("aria-label"), slider.Find("[data-slot=\"slider\"]").Attribute("data-row")));
    }

    [Fact]
    public void What_the_field_says_of_it_stays()
    {
        var page = Render(static () => Ui.Field[Ui.FieldLabel["Depot"], Ui.Combobox.Bind(() => _all.Depot).Items(new Depots()).Data(_data).Attributes(_more)]);

        Assert.Equal("f-depot-label", page.Find("[data-row]").Attribute("aria-labelledby"));
    }
}
