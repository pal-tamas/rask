using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Rask.Values;

namespace Parcels;

/// <summary>Days as they are typed and picked: the browser's own inputs, and shadcn's calendar, over what a member holds (scripts/shadcn/pictures.cs).</summary>
[Route("/days")]
public sealed partial class DaysPage : Component
{
    [Display(Name = "Pick-up day")]
    private DateOnly? Pickup { get; set; }

    [Display(Name = "Due")]
    private DateOnly Due { get; set; } = new(2027, 1, 5);

    [Display(Name = "Handed in")]
    private DateTime? HandedIn { get; set; }

    [Display(Name = "Opens")]
    private TimeOnly? Opens { get; set; }

    [Display(Name = "Delivery day")]
    private DateOnly? Delivery { get; set; }

    [Display(Name = "Stay")]
    private DateRange? Stay { get; set; } = DateRange.Create(new DateOnly(2027, 1, 20), new DateOnly(2027, 2, 9));

    [Display(Name = "Date of birth")]
    private DateOnly? Born { get; set; } = new(1987, 5, 14);

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Field.Bind(() => Pickup),
            Ui.Field.Bind(() => Due),
            Ui.Field.Bind(() => HandedIn),
            Ui.Field.Bind(() => Opens),
            Ui.Field.Bind(() => Delivery)[Ui.Calendar],
            Ui.Field.Bind(() => Stay)[Ui.Calendar.NumberOfMonths(2)],
            Ui.Field.Bind(() => Born)[Ui.Calendar.Dropdown()],
            Output[string.Create(CultureInfo.InvariantCulture, $"{Pickup:yyyy-MM-dd}|{Due:yyyy-MM-dd}|{HandedIn:yyyy-MM-ddTHH:mm}|{Opens:HH:mm}|{Delivery:yyyy-MM-dd}|{Stay?.From:yyyy-MM-dd}/{Stay?.To:yyyy-MM-dd}|{Born:yyyy-MM-dd}")]];
}
