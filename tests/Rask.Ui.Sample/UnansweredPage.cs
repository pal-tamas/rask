namespace Parcels;

/// <summary>A form of one control that is turned on and off, for presses made before the page has answered: what it holds is said as it is saved.</summary>
[Route("/unanswered")]
public sealed partial class UnansweredPage : Component
{
    private sealed class Report
    {
        public List<string> Shelves { get; set; } = [];

        public List<int> Towns { get; set; } = [];

        public List<string> Kinds { get; set; } = [];

        public string Plan { get; set; } = "";

        public bool Agreed { get; set; }

        public bool Alerts { get; set; }

        public bool Bold { get; set; }

        public List<string> Marks { get; set; } = [];

        public List<DateOnly> Days { get; set; } = [];
    }

    private static readonly string[] Names = ["Glock", "Beretta", "Walther"];

    private readonly Report _report = new();
    private string _saved = "";

    /// <summary>The control.</summary>
    [QueryParam] public string? Shown { get; set; }

    protected override Component? Render() => Main.Class("p-4")[
        Form.Model(_report).OnSubmit(Save).Class("grid max-w-md gap-4")[
            Div.Id(Shown)[Control()],
            Ui.Button.Submit.Id("save")["Save"]
        ],
        P.Id("saved")[_saved],
        // Waits as long as the line does: once it shows that, so much time has passed since whatever was pressed before it.
        Ui.Button.Outline.Id("wait").OnClick(static () => { })["Wait"]
    ];

    private Component? Control() => Shown switch
    {
        "shelves" => Ui.Select.Bind(() => _report.Shelves)[
            Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose…")],
            Ui.SelectContent[Names.Select(name => Ui.SelectItem.Key(name).Value(name)[name])]],
        "towns" => Ui.Field.Bind(() => _report.Towns)[Ui.Combobox.Items(Town.Choices())],
        "kinds" => Ui.Combobox.Bind(() => _report.Kinds).Items(Names),
        "plan" => Ui.RadioGroup.Bind(() => _report.Plan)[Ui.RadioGroupItem.Value("free"), Ui.RadioGroupItem.Value("pro")],
        "agreed" => Ui.Checkbox.Bind(() => _report.Agreed),
        "alerts" => Ui.Switch.Bind(() => _report.Alerts),
        "bold" => Ui.Toggle.Bind(() => _report.Bold)["Bold"],
        "marks" => Ui.ToggleGroup.Bind(() => _report.Marks)[Ui.ToggleGroupItem.Value("b")["B"], Ui.ToggleGroupItem.Value("i")["I"]],
        "days" => Ui.Calendar.Bind(() => _report.Days).Month(new DateOnly(2026, 3, 1)),
        "menu" => Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button["Columns"]],
            Ui.DropdownMenuContent[
                Ui.DropdownMenuCheckboxItem.Bind(() => _report.Agreed)["Ticked"],
                Ui.DropdownMenuRadioGroup.Bind(() => _report.Plan)[Ui.DropdownMenuRadioItem.Value("free")["Free"], Ui.DropdownMenuRadioItem.Value("pro")["Pro"]]]],
        "loose" => [Ui.Toggle["Loose"], Ui.ToggleGroup.Multiple()[Ui.ToggleGroupItem.Value("first")["First"], Ui.ToggleGroupItem.Value("second")["Second"]]],
        _ => null,
    };

    private void Save() => _saved = "saved " + Shown switch
    {
        "shelves" => string.Join(',', _report.Shelves),
        "towns" => string.Join(',', _report.Towns),
        "kinds" => string.Join(',', _report.Kinds),
        "plan" => _report.Plan,
        "agreed" => _report.Agreed.ToString(),
        "menu" => $"{_report.Agreed} {_report.Plan}",
        "alerts" => _report.Alerts.ToString(),
        "bold" => _report.Bold.ToString(),
        "marks" => string.Join(',', _report.Marks),
        "days" => string.Join(',', _report.Days.Select(static day => day.Day)),
        _ => "",
    };
}
