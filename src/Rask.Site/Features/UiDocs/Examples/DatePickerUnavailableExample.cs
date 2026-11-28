namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatePickerUnavailableExample : Component
{
    private static readonly DateOnly Today = Clock.Today;

    protected override Component? Render() =>
        Div.Class("max-w-xs")[
            Ui.DatePicker.Value(default(DateOnly)).Type(Ui.DatePickerType.Button).Unavailable([Today.AddDays(-1), Today.AddDays(1)])
        ];
}
