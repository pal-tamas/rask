using System.Globalization;

namespace Parcels;

/// <summary>Numbers as they are typed: a decimal in the reader's marks, a whole number with none (scripts/shadcn/pictures.cs).</summary>
[Route("/amounts")]
public sealed partial class AmountsPage : Component
{
    private decimal? Weight { get; set; }

    private int Year { get; set; } = 2026;

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Field.Bind(() => Weight),
            Ui.Field.Bind(() => Year),
            Ui.Button.OnClick(StateHasChanged)["Say"],
            Output[string.Create(CultureInfo.InvariantCulture, $"{Weight}|{Year}")]];
}
