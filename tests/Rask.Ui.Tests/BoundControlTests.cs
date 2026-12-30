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

    private static readonly ChoiceRow<Guid>[] _rows = [new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "North")];

    public static TheoryData<string> Controls => [.. Every.Keys];

    private static Dictionary<string, Func<Component>> Every { get; } = new(StringComparer.Ordinal)
    {
        ["Input"] = static () => Ui.Input.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data),
        ["Input of a number"] = static () => Ui.Input.Bind(() => _all.Amount).Id("own").Aria(_aria).Data(_data),
        ["InputGroupInput"] = static () => Ui.InputGroup[Ui.InputGroupInput.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data)],
        ["SidebarInput"] = static () => Ui.SidebarInput.Bind(() => _all.Name).Id("own").Aria(_aria).Data(_data),
        ["Textarea"] = static () => Ui.Textarea.Bind(() => _all.Notes).Id("own").Aria(_aria).Data(_data),
        ["InputGroupTextarea"] = static () => Ui.InputGroup[Ui.InputGroupTextarea.Bind(() => _all.Notes).Id("own").Aria(_aria).Data(_data)],
        ["Checkbox"] = static () => Ui.Checkbox.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data),
        ["Switch"] = static () => Ui.Switch.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data),
        ["Toggle"] = static () => Ui.Toggle.Bind(() => _all.Insured).Id("own").Aria(_aria).Data(_data)["B"],
        ["ToggleGroup"] = static () => Ui.ToggleGroup.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data),
        ["RadioGroup"] = static () => Ui.RadioGroup.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data),
        ["NativeSelect"] = static () => Ui.NativeSelect.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data),
        ["Select"] = static () => Ui.Select.Bind(() => _all.Kind).Id("own").Aria(_aria).Data(_data),
        ["Select of rows"] = static () => Ui.Select.Bind(() => _all.Depot).Items(_rows).Id("own").Aria(_aria).Data(_data),
        ["Combobox"] = static () => Ui.Combobox.Bind(() => _all.Depot).Items(new Depots()).Id("own").Aria(_aria).Data(_data),
        ["Combobox of several"] = static () => Ui.Combobox.Bind(() => _all.Depots).Items(new Depots()).Id("own").Aria(_aria).Data(_data),
        ["Select bound to nothing"] = static () => Ui.Select.Items(_rows).Id("own").Aria(_aria).Data(_data),
        ["Combobox bound to nothing"] = static () => Ui.Combobox.Items(_rows).Id("own").Aria(_aria).Data(_data),
        ["Calendar"] = static () => Ui.Calendar.Bind(() => _all.Day).Id("own").Aria(_aria).Data(_data),
    };

    [Theory]
    [MemberData(nameof(Controls))]
    public void It_says_what_the_page_says_of_it(string control)
    {
        var page = Render(Every[control]);

        var own = page.Find("#own");

        Assert.Equal("Said here", own.Attribute("aria-label"));
        Assert.Equal("7", own.Attribute("data-row"));
        Assert.Single(page.FindAll("[data-row]"));
    }

    // Cells have an id each, and a slider's thumbs a name each: what stands for the control says the rest.
    [Fact]
    public void A_code_and_a_slider_say_it_where_a_name_belongs()
    {
        var code = Render(static () => Ui.InputOTP.Bind(() => _all.Code).Aria(_aria).Data(_data));
        var slider = Render(static () => Ui.Slider.Bind(() => _all.Amount).Aria(_aria).Data(_data));

        Assert.Equal(("Said here", "7"), (code.Find("[role=\"group\"]").Attribute("aria-label"), code.Find("[role=\"group\"]").Attribute("data-row")));
        Assert.Equal(("Said here", "7"), (slider.Find("[type=\"range\"]").Attribute("aria-label"), slider.Find("[data-slot=\"slider\"]").Attribute("data-row")));
    }

    [Fact]
    public void What_the_field_says_of_it_stays()
    {
        var page = Render(static () => Ui.Field[Ui.FieldLabel["Depot"], Ui.Combobox.Bind(() => _all.Depot).Items(new Depots()).Data(_data)]);

        Assert.Equal("f-depot-label", page.Find("[data-row]").Attribute("aria-labelledby"));
    }
}
