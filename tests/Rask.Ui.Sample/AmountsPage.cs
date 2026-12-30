using System.Globalization;
using Rask.Values;

namespace Parcels;

/// <summary>Numbers as they are typed: a decimal and an amount of money in the reader's marks, a whole number with none (scripts/shadcn/pictures.cs).</summary>
[Route("/amounts")]
public sealed partial class AmountsPage : Component
{
    private decimal? Weight { get; set; }

    private Money? Price { get; set; }

    private int Year { get; set; } = 2026;

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Ui.Field.Bind(() => Weight),
            Ui.Field.Bind(() => Price),
            Ui.Field.Bind(() => Year),
            Output[string.Create(CultureInfo.InvariantCulture, $"{Weight}|{Price?.Amount} {Price?.Currency.Code}|{Year}")]];
}
