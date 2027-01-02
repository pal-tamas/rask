using Rask.Core;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>The pickers: a month paged, a list walked and a colour dragged are sent when a value is chosen, not before.</summary>
public sealed partial class KitPickerFramePage : KitFramePage
{
    private DateOnly _day = new(2026, 1, 15);
    private UiDateRange _stay;
    private DateOnly _arrival = new(2026, 1, 15);
    private DateOnly _typed = new(2026, 1, 15);
    private TimeOnly? _time = new TimeOnly(9, 30);
    private TimeOnly? _typedTime = new TimeOnly(9, 30);
    private string _color = "#ef4444";
    private DateTime _when = new(2026, 1, 15, 9, 30, 0);
    private UiDateTimeRange _window;

    protected override Component? Render() =>
        Div.Id("stage")[
            Part("calendar", Ui.Calendar.Value(_day).Key("day").OnChange(d => _day = d)),
            Part("calendar-range", Ui.Calendar.Range.Value(_stay).Key("stay").OnChange(r => _stay = r)),
            Part("date-picker", Ui.DatePicker.Value(_arrival).Type(Ui.DatePickerType.Button).Key("arrival").Id("arrival").OnChange(d => _arrival = d)),
            Part("date-picker-input", Ui.DatePicker.Value(_typed).Key("typed").Id("typed").Type(Ui.DatePickerType.Input).OnChange(d => _typed = d)),
            Part("time-picker", Ui.TimePicker.Value(_time).Key("time").Id("time").OnChange(t => _time = t)),
            Part("time-picker-input", Ui.TimePicker.Value(_typedTime).Key("typed-time").Id("typed-time").Type(Ui.TimePickerType.Input).OnChange(t => _typedTime = t)),
            Part("color-picker", Ui.ColorPicker.Value(_color).Id("color").OnChange(c => _color = c)),
            Part("datetime-picker", Ui.DatetimePicker.Value(_when).Key("when").Id("when").Locale("en-US").OnChange(d => _when = d)),
            Part("datetime-picker-range", Ui.DatetimePicker.Range.Value(_window).Key("window").Id("window").Locale("en-US").OnChange(r => _window = r))
        ];
}

/// <summary>The select family: every kind of list the runtime keeps in the browser (<c>data-rask-list</c>).</summary>
public sealed partial class KitSelectFramePage : KitFramePage
{
    private readonly Answers _answers = new();
    private string? _fruit = "b";
    private string? _city;
    private string? _found;
    private string _state = string.Empty;
    private List<string> _tags = ["Alpha"];
    private List<string> _typedTags = ["Alpha"];
    private string _sought = string.Empty;

    private sealed class Answers
    {
        public string? Fruit { get; set; } = "b";

        public string State { get; set; } = string.Empty;

        public List<string> Fruits { get; set; } = ["b"];

        public List<string> Tags { get; set; } = ["Alpha"];

        public List<string> TypedTags { get; set; } = ["Alpha"];
    }

    protected override Component? Render() =>
        Div.Id("stage")[
            Part("select-native", Ui.Select.Value(_fruit).Id("native").OnChange(v => _fruit = v)[Options()]),
            Part("select", Ui.Select.Value(_fruit).Listbox.Id("listbox").Placeholder("Choose…").OnChange(v => _fruit = v)[Options()]),
            Part("select-bound", Ui.Select.Bind(() => _answers.Fruit).Listbox.Id("bound").Placeholder("Choose…")[Options()]),
            Part("select-multiple-bound", Ui.Select.Bind(() => _answers.Fruits).Listbox.Multiple().Id("multiple-bound").Placeholder("Choose…")[Options()]),
            Part("select-searchable", Ui.Select.Value(_city).Listbox.Searchable().Id("searchable").Placeholder("Choose…").OnChange(v => _city = v)[Options()]),
            Part("select-searched", Ui.Select.Value(_found).Listbox.Searchable().Filter(false).Id("searched").Placeholder("Choose…").OnChange(v => _found = v)[
                Ui.SelectSearch.OnInput(text => _sought = text).Debounce(500.Milliseconds),
                Options()
            ], Span.Id("sought")[_sought]),
            Part("select-combobox", Ui.Select.Value(_city).Combobox.Id("combobox").Placeholder("Choose…").OnChange(v => _city = v)[Options()]),
            Part("autocomplete", Ui.Autocomplete.Value(_state).Id("autocomplete").OnChange(v => _state = v)[
                Ui.AutocompleteItem.Key("al")["Alabama"], Ui.AutocompleteItem.Key("ak")["Alaska"], Ui.AutocompleteItem.Key("az")["Arizona"]
            ]),
            Part("autocomplete-bound", Ui.Autocomplete.Bind(() => _answers.State).Id("autocomplete-bound")[
                Ui.AutocompleteItem.Key("al")["Alabama"], Ui.AutocompleteItem.Key("ak")["Alaska"], Ui.AutocompleteItem.Key("az")["Arizona"]
            ]),
            Part("pillbox", Ui.Pillbox.Values(_tags).Id("pillbox").Placeholder("Choose…").OnChange(v => _tags = [.. v])[
                Ui.PillboxOption["Alpha"], Ui.PillboxOption["Beta"], Ui.PillboxOption["Gamma"]
            ]),
            Part("pillbox-combobox", Ui.Pillbox.Values(_typedTags).Combobox.Id("pillbox-combobox").Placeholder("Choose…").OnChange(v => _typedTags = [.. v])[
                Ui.PillboxOption["Alpha"], Ui.PillboxOption["Beta"], Ui.PillboxOption["Gamma"]
            ]),
            Part("pillbox-bound", Ui.Pillbox.Bind(() => _answers.Tags).Id("pillbox-bound").Placeholder("Choose…")[
                Ui.PillboxOption["Alpha"], Ui.PillboxOption["Beta"], Ui.PillboxOption["Gamma"]
            ]),
            Part("pillbox-combobox-bound", Ui.Pillbox.Bind(() => _answers.TypedTags).Combobox.Id("pillbox-combobox-bound").Placeholder("Choose…")[
                Ui.PillboxOption["Alpha"], Ui.PillboxOption["Beta"], Ui.PillboxOption["Gamma"]
            ])
        ];

    private static IEnumerable<Component> Options() =>
    [
        Ui.SelectOption.Key("a").Value("a")["Alpha"],
        Ui.SelectOption.Key("b").Value("b")["Beta"],
        Ui.SelectOption.Key("c").Value("c")["Gamma"],
        Ui.SelectOption.Key("d").Value("d")["Delta"],
    ];
}

/// <summary>A chart: the pointer's row, cursor and tooltip are drawn in the browser.</summary>
public sealed partial class KitChartFramePage : KitFramePage
{
    private static readonly Visit[] Visits = [new("Mon", 12), new("Tue", 18), new("Wed", 9), new("Thu", 22), new("Fri", 17)];

    protected override Component? Render() =>
        Div.Id("stage")[
            Part("chart", Ui.Chart.Value(Visits).Class("aspect-3/1")[
                Ui.ChartSvg[
                    Ui.ChartLine.Field((Visit v) => v.Visitors),
                    Ui.ChartAxis.X.Field((Visit v) => v.Day)[Ui.ChartAxisLine, Ui.ChartAxisTick],
                    Ui.ChartAxis.Y[Ui.ChartAxisGrid, Ui.ChartAxisTick],
                    Ui.ChartCursor
                ],
                Ui.ChartTooltip[
                    Ui.ChartTooltipHeading.Field((Visit v) => v.Day),
                    Ui.ChartTooltipValue.Field((Visit v) => v.Visitors).Label("Visitors")
                ]
            ])
        ];

    private sealed record Visit(string Day, int Visitors);
}

/// <summary>The editor: typing and its toolbar are the engine's, and only the value is sent.</summary>
public sealed partial class KitEditorFramePage : KitFramePage
{
    private string _notes = "<p>Hello</p>";

    protected override Component? Render() =>
        Div.Id("stage")[Part("editor", Ui.Editor.Value(_notes).OnChange(v => _notes = v))];
}

/// <summary>The toggle that tells the page, and the carousel.</summary>
public sealed partial class KitOwnFramePage : KitFramePage
{
    private bool _muted;

    protected override Component? Render() =>
        Div.Id("stage")[
            Part("toggle-heard", Ui.Toggle.Icon(Ui.IconName.SpeakerWave).Label("Mute").Checked(_muted).OnChange(v => _muted = v)),
            Part("carousel", Ui.Carousel[Div.Class("carousel-item")["One"], Div.Class("carousel-item")["Two"]]),
            // Below the fold, so nothing loads it but the reader coming to it.
            Part("lazy", Div.Style("height:2400px"), Lazy.Placeholder(Div.Id("lazy-placeholder")[Ui.Skeleton])[Ui.Card[Ui.Heading["Sales"]]])
        ];
}

/// <summary>
///     The kit's two questions: a form that asks before its unsaved edits are left, an action that asks before it goes,
///     and the dialog each asks in.
/// </summary>
public sealed partial class KitLeaveFramePage : KitFramePage
{
    private readonly Draft _draft = new();
    private int _deleted;

    protected override Component? Render() =>
        Div.Id("stage")[
            Part("confirm-leave",
                Form.Model(_draft).OnSubmit(_ => { }).NoValidate(true).ConfirmLeave("Leave without saving?")[
                    Input.Bind(() => _draft.Title).Id("leave-title"),
                    Button.Type(ButtonType.Submit)["Save"]
                ],
                NavLink.Href("/elsewhere").Id("leave-go")["Elsewhere"],
                Ui.ConfirmLeave.Stay("Stay").Leave("Leave")),
            Part("confirm",
                Ui.Button.Danger.Id("confirm-delete").OnClick(() => _deleted++).Confirm("Delete the partner?")["Delete"],
                Ui.Button.Danger.Id("confirm-wipe").OnClick(() => _deleted++).Confirm("Type the name", expect: "Acme")["Wipe"],
                Ui.Confirm.No("No").Yes("Yes"))
        ];

    private sealed class Draft
    {
        public string Title { get; set; } = string.Empty;
    }
}
